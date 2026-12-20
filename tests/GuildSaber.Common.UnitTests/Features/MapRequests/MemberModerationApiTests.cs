extern alias Client;
using System.Net;
using AwesomeAssertions;
using Client::GuildSaber.Api.Shared;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using MemberRequests = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests;
using MemberResponses = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;
using Moderate = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests.ModerateMember;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string ModerationUrl = $"{MembersUrl}/2/moderation";
    private const string HistoryUrl = "guilds/1/moderation-history";
    private const string BansUrl = "guilds/1/bans";

    private const Member.EPermission AllTeams =
        Member.EPermission.MemberTeam | Member.EPermission.RankingTeam | Member.EPermission.ScoringTeam;

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MemberModeration_ShouldRevokeTeamAccessImmediatelyAndRequireFreshAdmission(bool ban)
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        var db = database.Context;
        var leader = new PlayerId(1);
        db.Members.Add(CreateJoinedMember(_applicant, AllTeams));
        db.ContextMembers.AddRange(
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = _applicant },
            new ContextMember { GuildId = _guild, ContextId = _target, PlayerId = _applicant },
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = leader });
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var guilds = client.Guilds;
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);

            AsPlayer(http, leader);
            const string reason = "Please follow the guild rules.";
            Moderate action = ban ? new Moderate.Ban(_createdAt, reason) : new Moderate.Kick(_createdAt);
            (await guilds.ModerateMemberAsync(_guild, _applicant, action)).IsSuccess.Should().BeTrue();
            var removed = await db.Members.SingleAsync(x => x.PlayerId == _applicant);
            removed.JoinState.Should().Be(ban ? Member.EJoinState.Banned : Member.EJoinState.None);
            removed.Permissions.Should().Be(Member.EPermission.None);
            removed.EditedAt.Should().Be(_transitionAt);
            (await db.ContextMembers.SingleAsync()).PlayerId.Should().Be(leader);

            var options = new PaginatedRequestOptions<MemberRequests.EMemberSorters>();
            (await guilds.GetMembersAsync(_guild, default, options)).Value.Data.Single().PlayerId.Should().Be(leader);
            (await http.GetAsync($"{MembersUrl}/2")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.Players.GetExtendedByIdAsync(_applicant)).Value!.Members.Should().BeEmpty();
            var bans = (await guilds.GetBansAsync(_guild, default, options)).Value;
            bans.TotalCount.Should().Be(ban ? 1 : 0);

            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var message = (await client.Notifications.GetAsync()).Value.Data.Single();
            message.Kind.Should().Be(ban ? NotificationKind.GuildMemberBanned : NotificationKind.GuildMemberKicked);
            message.GuildId.Should().Be(_guild);
            message.Reason.Should().Be(ban ? reason : null);
            if (ban)
            {
                (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
                AsPlayer(http, leader);
                var byId = await guilds.GetBansAsync(_guild, new MemberRequests.BanFilters("#2"), options);
                var banned = byId.Value.Data.Single();
                banned.Should().Be(bans.Data.Single());
                (await guilds.GetBansAsync(_guild, new MemberRequests.BanFilters("#1"), options))
                    .Value.TotalCount.Should().Be(0);
                (await guilds.GetBansAsync(_guild, new MemberRequests.BanFilters("MuNiTy"), options))
                    .Value.TotalCount.Should().Be(1);
                banned.PlayerId.Should().Be(_applicant);
                banned.JoinState.Should().Be(MemberResponses.EJoinState.Banned);
                var stale = new { type = "Unban", expectedEditedAt = _createdAt };
                (await http.PostAsJsonAsync(ModerationUrl, stale)).StatusCode.Should().Be(HttpStatusCode.Conflict);
                (await guilds.ModerateMemberAsync(_guild, _applicant, new Moderate.Unban(banned.EditedAt)))
                    .IsSuccess.Should().BeTrue();
                (await guilds.GetBansAsync(_guild, default, options)).Value.Data.Should().BeEmpty();
                AsPlayer(http, _applicant);
                var messages = (await client.Notifications.GetAsync()).Value.Data;
                messages.Select(x => x.Kind).Should()
                    .Equal(NotificationKind.GuildMemberUnbanned, NotificationKind.GuildMemberBanned);
                messages[0].Reason.Should().BeNull();
            }

            var inactive = await db.Members.SingleAsync(x => x.PlayerId == _applicant);
            inactive.JoinState.Should().Be(Member.EJoinState.None);
            inactive.Permissions.Should().Be(Member.EPermission.None);
            (await db.ContextMembers.AnyAsync(x => x.PlayerId == _applicant)).Should().BeFalse();
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await db.ContextMembers.CountAsync(x => x.PlayerId == _applicant)).Should().Be(2);
            var rejoined = await db.Members.SingleAsync(x => x.PlayerId == _applicant);
            rejoined.Permissions.Should().Be(Member.EPermission.None);
            rejoined.EditedAt.Should().BeAfter(inactive.EditedAt);
            AsPlayer(http, leader);
            (await http.PostAsJsonAsync(ModerationUrl, action)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            var staleRoles = new MemberRequests.SetMemberRoles(MemberResponses.EPermission.None,
                MemberResponses.EPermission.RankingTeam, _createdAt);
            (await http.PutAsJsonAsync(MemberRolesUrl, staleRoles)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await guilds.SetMemberRolesAsync(_guild, _applicant,
                    staleRoles with { ExpectedEditedAt = rejoined.EditedAt }))
                .IsSuccess.Should().BeTrue();
            (await db.ContextMembers.CountAsync(x => x.PlayerId == _applicant)).Should().Be(2);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task MemberModeration_ShouldCloseOnlyTheSelectedApplicationAndBlockReapplicationUntilUnbanned()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            var leader = new PlayerId(1);
            await ConfigureAdmissionAsync(database, requireSubmission: true);
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Accepted);

            AsPlayer(http, leader);
            var first = (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single();
            var banMember = new { type = "Ban", expectedEditedAt = first.SubmittedAt };
            (await http.PostAsJsonAsync(ModerationUrl, banMember)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            const string reason = "Duplicate account";
            var ban = new Moderate.BanApplicant(first.Id, $"  {reason} ");
            (await client.Guilds.ModerateMemberAsync(_guild, _applicant, ban)).IsSuccess.Should().BeTrue();
            (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Should().BeEmpty();
            var reviewed = await db.GuildApplications.SingleAsync();
            reviewed.ReviewedAt.Should().Be(_transitionAt);
            reviewed.ReviewedById.Should().Be(leader);
            reviewed.Accepted.Should().BeFalse();
            reviewed.RefusalReason.Should().Be(reason);
            (await http.PostAsJsonAsync($"{ApplicationsUrl}/{first.Id}/review", new { accept = true }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);

            AsPlayer(http, _applicant);
            var message = (await client.Notifications.GetAsync()).Value.Data.Single();
            message.Kind.Should().Be(NotificationKind.GuildMemberBanned);
            message.Reason.Should().Be(reason);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            var member = (await client.Players.GetExtendedAtMeAsync()).Value!.Members.Single();
            member.JoinState.Should().Be(MemberResponses.EJoinState.Banned);

            AsPlayer(http, leader);
            var unban = new { type = "Unban", expectedEditedAt = member.EditedAt };
            var attempts = await Task.WhenAll(http.PostAsJsonAsync(ModerationUrl, unban),
                http.PostAsJsonAsync(ModerationUrl, unban));
            attempts.Select(x => x.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
            AsPlayer(http, leader);
            (await http.PostAsJsonAsync<Moderate>(ModerationUrl, ban)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single().Id.Should().NotBe(first.Id);
            (await db.PlayerNotifications.CountAsync()).Should().Be(2);
            var history = await client.Guilds.GetModerationHistoryAsync(_guild, default,
                new PaginatedRequestOptions<MemberRequests.EHistorySorters>());
            history.Value.Data.Select(x => x.Action).Should().Equal(MemberResponses.EModerationAction.Unban,
                MemberResponses.EModerationAction.BanApplicant);
            history.Value.Data.Last().Reason.Should().Be(reason);
            (await db.ContextMembers.AnyAsync()).Should().BeFalse();
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MemberModeration_ShouldDenyTeamMembersAndManagersWithoutLeadership(bool manager)
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        db.Members.Add(CreateJoinedMember(_applicant));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var reviewer = new PlayerId(1);
            if (!manager)
                await db.Members.Where(x => x.PlayerId == reviewer)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Permissions, AllTeams));

            var kick = new { type = "Kick", expectedEditedAt = _createdAt };
            (await http.GetAsync(BansUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await http.GetAsync(HistoryUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await http.PostAsJsonAsync(ModerationUrl, kick)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, reviewer);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await http.GetAsync(BansUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await http.GetAsync(HistoryUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await http.PostAsJsonAsync(ModerationUrl, kick)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
        }, manager: manager);
    }

    [Test]
    public async Task MemberModeration_ShouldKeepOnlySuccessfulActionsAndPageSearchByPlayerOrModerator()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        database.Context.Members.Add(CreateJoinedMember(_applicant));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var guilds = client.Guilds;
            var leader = new PlayerId(1);
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            AsPlayer(http, leader);
            const string reason = "Guild rules";
            var kick = new Moderate.Kick(_createdAt, $"  {reason}  ");
            (await guilds.ModerateMemberAsync(_guild, _applicant, kick)).IsSuccess.Should().BeTrue();
            (await guilds.ModerateMemberAsync(_guild, _applicant, kick)).IsFailure.Should().BeTrue();
            AsPlayer(http, _applicant);
            (await http.GetAsync(HistoryUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            var member = (await client.Players.GetExtendedAtMeAsync()).Value!.Members.Single();
            AsPlayer(http, leader);
            (await guilds.ModerateMemberAsync(_guild, _applicant, new Moderate.Ban(member.EditedAt)))
                .IsSuccess.Should().BeTrue();

            using var response = await http.GetAsync(HistoryUrl);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await http.GetAsync("guilds/2/moderation-history")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await http.GetAsync($"{HistoryUrl}?pageSize=101")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Both actions share a frozen clock. The entry ID must break ties for every sort order.
            var options = new PaginatedRequestOptions<MemberRequests.EHistorySorters>(PageSize: 1);
            var first = (await guilds.GetModerationHistoryAsync(_guild, default, options)).Value;
            first.TotalCount.Should().Be(2);
            var ban = first.Data.Single();
            ban.Action.Should().Be(MemberResponses.EModerationAction.Ban);
            ban.Reason.Should().BeNull();
            var second = (await guilds.GetModerationHistoryAsync(_guild, default, options with { Page = 2 }))
                .Value.Data.Single();
            second.Action.Should().Be(MemberResponses.EModerationAction.Kick);
            second.PlayerId.Should().Be(_applicant);
            second.PlayerName.Should().Be("Community member");
            second.ModeratorId.Should().Be(leader);
            second.ModeratorName.Should().Be("Author");
            second.CreatedAt.Should().Be(_transitionAt);
            second.Reason.Should().Be(reason);
            foreach (var search in new[] { "#1", "#2", "mUnItY", "AUTH" })
            {
                var history = await guilds.GetModerationHistoryAsync(_guild, new MemberRequests.HistoryFilters(search),
                    options with { Order = EOrder.Asc });
                history.Value.TotalCount.Should().Be(2);
                history.Value.Data.Single().Should().Be(second);
            }

            foreach (var search in new[] { "#3", "Com%", "_", reason })
                (await guilds.GetModerationHistoryAsync(_guild, new MemberRequests.HistoryFilters(search), options))
                    .Value.TotalCount.Should().Be(0);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task MemberModeration_ShouldProtectLeadersAndRejectInvalidOrStaleActions()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        db.Members.Add(CreateJoinedMember(_applicant));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            AsPlayer(http, new PlayerId(1));
            var kick = new { type = "Kick", expectedEditedAt = _createdAt };
            (await http.PostAsJsonAsync($"{MembersUrl}/3/moderation", kick)).StatusCode.Should()
                .Be(HttpStatusCode.NotFound);
            (await http.PostAsJsonAsync("guilds/2/members/2/moderation", kick)).StatusCode.Should()
                .Be(HttpStatusCode.Forbidden);
            (await http.PostAsJsonAsync($"{MembersUrl}/1/moderation", kick)).StatusCode.Should()
                .Be(HttpStatusCode.Conflict);

            object[] invalid =
            [
                new { type = "Ban" },
                new { type = "BanApplicant" },
                new { type = "Kick", expectedEditedAt = _createdAt, reason = "invalid\0text" },
                new { type = "Ban", expectedEditedAt = _createdAt, reason = new string('x', 1001) }
            ];
            foreach (var request in invalid)
                (await http.PostAsJsonAsync(ModerationUrl, request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var unban = new { type = "Unban", expectedEditedAt = _createdAt };
            (await http.PostAsJsonAsync(ModerationUrl, unban)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            var grant = new MemberRequests.SetMemberRoles(MemberResponses.EPermission.None,
                MemberResponses.EPermission.MemberTeam, _createdAt);

            (await client.Guilds.SetMemberRolesAsync(_guild, _applicant, grant)).IsSuccess.Should().BeTrue();
            (await http.PostAsJsonAsync(ModerationUrl, kick)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            var teammate = await db.Members.SingleAsync(x => x.PlayerId == _applicant);
            teammate.Permissions.Should().Be(Member.EPermission.MemberTeam);

            await db.Members.Where(x => x.PlayerId == _applicant).ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Permissions, Member.EPermission.GuildLeader | Member.EPermission.MemberTeam));
            var banLeader = new { type = "Ban", expectedEditedAt = teammate.EditedAt };
            (await http.PostAsJsonAsync(ModerationUrl, banLeader)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
        });
    }
}