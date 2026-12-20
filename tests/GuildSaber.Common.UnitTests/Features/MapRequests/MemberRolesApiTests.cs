extern alias Client;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AwesomeAssertions;
using Client::GuildSaber.Api.Shared;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using MemberRequests = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests;
using Role = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses.EPermission;
using SetMemberRoles = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests.SetMemberRoles;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string MemberRolesUrl = $"{MembersUrl}/2/roles";
    private const string LeaderRolesUrl = $"{MembersUrl}/1/roles";
    private const string OtherGuildRolesUrl = "guilds/2/members/2/roles";

    [Test]
    public async Task GetGuilds_ShouldKeepSearchTextSeparateFromPagination()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, _) =>
        {
            var options =
                new PaginatedRequestOptions<Client::GuildSaber.Api.Features.Guilds.Http.GuildRequests.EGuildSorter>(
                    PageSize: 1);
            foreach (var search in new[] { "Test#Guild", "Test&page=2" })
            {
                var response = (await client.Guilds.GetAsync(search, options)).Value;
                response.Page.Should().Be(1);
                response.TotalCount.Should().Be(0);
            }
        });
    }

    [Test]
    public async Task GetMembers_ShouldSearchActiveMembersAndPageEqualNamesByPlayerId()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var teammate = new PlayerId(3);

        db.Players.Add(new Player
        {
            Id = teammate, CubeCommunityId = CubeCommunityId.TryParse("player-3").Value,
            Info = new PlayerInfo("Community member", "", "", _createdAt),
            Platform = default, LinkedAccounts = default, SubscriptionInfo = default
        });
        db.Members.AddRange(
            CreateJoinedMember(_applicant), CreateJoinedMember(teammate, Member.EPermission.ScoringTeam));
        await RunApiAsync(database, async (client, _) =>
        {
            var guilds = client.Guilds;
            var options = new PaginatedRequestOptions<MemberRequests.EMemberSorters>(
                PageSize: 1, SortBy: MemberRequests.EMemberSorters.PlayerName, Order: EOrder.Asc);
            var search = new MemberRequests.Filters("MuNiTy");
            var first = (await guilds.GetMembersAsync(_guild, search, options)).Value;
            var second = (await guilds.GetMembersAsync(_guild, search, options with { Page = 2 })).Value;
            first.TotalCount.Should().Be(2);
            first.Data.Single().PlayerName.Should().Be("Community member");
            first.Data.Single().PlayerId.Should().Be(_applicant);
            second.Data.Single().PlayerId.Should().Be(teammate);

            var outOfRange = (await guilds.GetMembersAsync(_guild, search,
                options with { Page = int.MaxValue, PageSize = 10 })).Value;
            outOfRange.TotalCount.Should().Be(2);
            outOfRange.Data.Should().BeEmpty();
            outOfRange.HasNextPage.Should().BeFalse();

            var byId = (await guilds.GetMembersAsync(_guild, new MemberRequests.Filters("#2"),
                new PaginatedRequestOptions<MemberRequests.EMemberSorters>())).Value;
            byId.Data.Single().PlayerId.Should().Be(_applicant);
            (await guilds.GetMembersAsync(_guild, new MemberRequests.Filters("Com%"),
                    new PaginatedRequestOptions<MemberRequests.EMemberSorters>())).Value.TotalCount
                .Should().Be(0);
            var staff = new MemberRequests.Filters(StaffOnly: true);
            (await guilds.GetMembersAsync(_guild, staff, new PaginatedRequestOptions<MemberRequests.EMemberSorters>()))
                .Value.Data.Select(x => x.PlayerId).Should()
                .BeEquivalentTo([new PlayerId(1), teammate]);

            await db.Members.Where(x => x.PlayerId == teammate)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.JoinState, Member.EJoinState.Banned));
            (await guilds.GetMembersAsync(_guild, staff, new PaginatedRequestOptions<MemberRequests.EMemberSorters>()))
                .Value.Data.Single().PlayerId.Should()
                .Be(new PlayerId(1));
            (await guilds.GetMembersAsync(_guild, search, new PaginatedRequestOptions<MemberRequests.EMemberSorters>()))
                .Value.Data.Single().PlayerId.Should().Be(_applicant);
        });
    }

    [Test]
    public async Task Applications_ShouldUseCurrentDiscordLinkAndRolesAfterChangesOnAnotherWorker()
    {
        await using var database = await TestDatabase.CreateAsync();
        database.Context.Members.Add(CreateJoinedMember(_applicant, Member.EPermission.MemberTeam));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;

            async Task<HttpStatusCode> GetApplicationsAsync(DiscordId discordId)
            {
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes($"{discordId}:test-key")));
                using var response = await http.GetAsync(ApplicationsUrl);
                return response.StatusCode;
            }

            var previous = DiscordId.TryCreate(2).Value;
            var current = DiscordId.TryCreate(3).Value;
            (await GetApplicationsAsync(previous)).Should().Be(HttpStatusCode.OK);
            (await GetApplicationsAsync(current)).Should().Be(HttpStatusCode.Unauthorized);

            await using var other = database.CreateContext();
            await other.Players.Where(x => x.Id == _applicant)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.DiscordId, current));
            (await GetApplicationsAsync(previous)).Should().Be(HttpStatusCode.Unauthorized);
            (await GetApplicationsAsync(current)).Should().Be(HttpStatusCode.OK);

            await other.Members.Where(x => x.PlayerId == _applicant && x.GuildId == _guild)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Permissions, Member.EPermission.None));
            (await GetApplicationsAsync(current)).Should().Be(HttpStatusCode.Forbidden);
        });
    }

    [Test]
    public async Task SetMemberRoles_ShouldImmediatelyGrantAndRevokeAccessToApplications()
    {
        await using var database = await TestDatabase.CreateAsync();
        database.Context.Members.Add(CreateJoinedMember(_applicant));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var leader = new PlayerId(1);
            const Role teams = Role.MemberTeam | Role.RankingTeam | Role.ScoringTeam;
            var grant = new SetMemberRoles(Role.None, teams, _createdAt);

            (await http.PutAsJsonAsync(MemberRolesUrl, grant)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            AsPlayer(http, leader);
            (await http.PutAsJsonAsync(OtherGuildRolesUrl, grant)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.Guilds.SetMemberRolesAsync(_guild, _applicant, grant)).IsSuccess.Should().BeTrue();

            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);
            var member = (await client.Players.GetExtendedAtMeAsync()).Value!.Members.Single();

            member.Permissions.Should().Be(teams);
            var revoke = new SetMemberRoles(teams, Role.None, member.EditedAt);

            (await http.PutAsJsonAsync(MemberRolesUrl, revoke)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            AsPlayer(http, leader);
            (await http.PutAsJsonAsync(MemberRolesUrl, revoke with { ExpectedEditedAt = _createdAt }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await http.PutAsJsonAsync(MemberRolesUrl, revoke)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.Players.GetExtendedAtMeAsync()).Value!.Members.Single().Permissions.Should().Be(Role.None);
        });
    }

    [Test]
    public async Task SetMemberRoles_ShouldRejectMissingFieldsAndNonTeamPermissionsInEitherMask()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            AsPlayer(http, new PlayerId(1));
            const Role unknown = (Role)(1 << 10);
            object[] invalid =
            [
                new { roles = Role.MemberTeam, expectedEditedAt = _createdAt },
                new { expectedRoles = Role.None, expectedEditedAt = _createdAt },
                new { expectedRoles = Role.None, roles = Role.MemberTeam },
                new SetMemberRoles(Role.None, Role.GuildLeader | Role.RankingTeam, _createdAt),
                new SetMemberRoles(Role.GuildLeader, Role.None, _createdAt),
                new SetMemberRoles(Role.None, unknown, _createdAt),
                new SetMemberRoles(unknown, Role.None, _createdAt)
            ];

            foreach (var request in invalid)
                (await http.PutAsJsonAsync(LeaderRolesUrl, request)).StatusCode.Should()
                    .Be(HttpStatusCode.BadRequest, "the submitted roles are invalid in {0}", request);

            (await database.Context.Members.SingleAsync()).Permissions.Should().Be(Member.EPermission.GuildLeader);
        });
    }

    [Test]
    public async Task SetMemberRoles_ShouldPreserveLeadershipAndRejectCompetingEdits()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            const Member.EPermission retained = Member.EPermission.GuildLeader | (Member.EPermission)(1 << 10);
            await db.Members.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Permissions, retained | Member.EPermission.RankingTeam));
            AsPlayer(http, new PlayerId(1));

            var edits = await Task.WhenAll(
                http.PutAsJsonAsync(LeaderRolesUrl, new SetMemberRoles(Role.RankingTeam, Role.MemberTeam, _createdAt)),
                http.PutAsJsonAsync(LeaderRolesUrl,
                    new SetMemberRoles(Role.RankingTeam, Role.ScoringTeam, _createdAt)));

            edits.Select(x => x.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
            var winner = edits[0].IsSuccessStatusCode ? Member.EPermission.MemberTeam : Member.EPermission.ScoringTeam;
            var founder = await db.Members.SingleAsync();
            founder.Permissions.Should().Be(retained | winner);
            founder.JoinState.Should().Be(Member.EJoinState.Joined);
        });
    }

    [Test]
    public async Task SetMemberRoles_ShouldLimitManagersToActiveMembersInTheRequestedGuild()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        db.Members.Add(CreateJoinedMember(_applicant));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            AsPlayer(http, new PlayerId(1));
            var grant = new SetMemberRoles(Role.None, Role.RankingTeam, _createdAt);

            (await http.PutAsJsonAsync(OtherGuildRolesUrl, grant)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await http.PutAsJsonAsync(MemberRolesUrl, grant)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var revoke = new SetMemberRoles(Role.RankingTeam, Role.None, _createdAt);

            foreach (var state in Enum.GetValues<Member.EJoinState>().Where(x => x != Member.EJoinState.Joined))
            {
                await db.Members.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.JoinState, state));
                (await http.PutAsJsonAsync(MemberRolesUrl, revoke)).StatusCode.Should()
                    .Be(HttpStatusCode.NotFound, "the member's join state is {0}", state);
            }

            (await db.Members.SingleAsync()).Permissions.Should().Be(Member.EPermission.RankingTeam);
        }, manager: true);
    }

    private static Member CreateJoinedMember(
        PlayerId playerId, Member.EPermission permissions = Member.EPermission.None) => new()
    {
        GuildId = _guild, PlayerId = playerId, CreatedAt = _createdAt, EditedAt = _createdAt,
        Permissions = permissions, JoinState = Member.EJoinState.Joined, Priority = 1
    };
}