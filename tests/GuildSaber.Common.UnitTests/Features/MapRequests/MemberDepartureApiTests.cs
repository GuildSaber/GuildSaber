extern alias Client;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using DepartGuild = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests.DepartGuild;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string DepartureUrl = $"{MembersUrl}/departure";

    [Test]
    public async Task MemberDeparture_ShouldWithdrawOnlyTheCurrentApplicationAndAllowReapplication()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            await ConfigureAdmissionAsync(database, requireSubmission: true);
            AsPlayer(http, _applicant);
            (await http.PostAsJsonAsync(MembersUrl, new { introduction = "Private introduction" }))
                .StatusCode.Should().Be(HttpStatusCode.Accepted);
            var first = await db.GuildApplications.SingleAsync();
            var member = (await client.Players.GetExtendedAtMeAsync()).Value!.Members.Single();
            var request = new DepartGuild.Withdraw(member.EditedAt);
            (await http.PostAsJsonAsync(DepartureUrl, new { type = "Leave", expectedEditedAt = member.EditedAt }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);

            (await client.Guilds.DepartGuildAtMeAsync(_guild, request)).IsSuccess.Should().BeTrue();
            (await db.GuildApplications.AnyAsync()).Should().BeFalse();
            (await db.Members.SingleAsync(x => x.PlayerId == _applicant)).JoinState.Should().Be(Member.EJoinState.None);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
            var second = await db.GuildApplications.SingleAsync();
            second.Id.Should().NotBe(first.Id);
            second.Introduction.Should().BeNull();
            (await http.PostAsJsonAsync<DepartGuild>(DepartureUrl, request)).StatusCode.Should()
                .Be(HttpStatusCode.Conflict);

            AsPlayer(http, new PlayerId(1));
            (await http.PostAsJsonAsync($"{ApplicationsUrl}/{first.Id}/review", new { accept = true }))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single().Id.Should().Be(second.Id);
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
            (await db.GuildModerationEntries.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task MemberDeparture_ShouldRevokeStaffAccessAndRejectStaleOrRepeatedRequests()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        var db = database.Context;
        db.Members.Add(CreateJoinedMember(_applicant, AllTeams));
        db.ContextMembers.AddRange(
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = _applicant },
            new ContextMember { GuildId = _guild, ContextId = _target, PlayerId = _applicant },
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = new PlayerId(1) });
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            var leave = new { type = "Leave", expectedEditedAt = _createdAt };
            (await http.PostAsJsonAsync(DepartureUrl, leave)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await http.PostAsJsonAsync("guilds/2/members/departure", leave)).StatusCode.Should()
                .Be(HttpStatusCode.NotFound);
            (await http.PostAsJsonAsync(DepartureUrl, new { type = "Leave" })).StatusCode.Should()
                .Be(HttpStatusCode.BadRequest);
            (await http.PostAsJsonAsync(DepartureUrl, new { type = "Ban", expectedEditedAt = _createdAt }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await http.PostAsJsonAsync(DepartureUrl, new { type = "Withdraw", expectedEditedAt = _createdAt }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);

            var attempts = await Task.WhenAll(http.PostAsJsonAsync(DepartureUrl, leave),
                http.PostAsJsonAsync(DepartureUrl, leave));
            attempts.Select(x => x.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var inactive = await db.Members.SingleAsync(x => x.PlayerId == _applicant);
            inactive.JoinState.Should().Be(Member.EJoinState.None);
            inactive.Permissions.Should().Be(Member.EPermission.None);
            (await db.ContextMembers.SingleAsync()).PlayerId.Should().Be(new PlayerId(1));
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
            (await db.GuildModerationEntries.AnyAsync()).Should().BeFalse();

            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await http.PostAsJsonAsync(DepartureUrl, leave)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await db.ContextMembers.CountAsync(x => x.PlayerId == _applicant)).Should().Be(2);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task MemberDeparture_ShouldProtectLeadersAndPreventEscapingABan()
    {
        await using var database = await TestDatabase.CreateAsync();
        database.Context.Members.Add(CreateJoinedMember(_applicant));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var leader = new PlayerId(1);
            AsPlayer(http, leader);
            var leave = new { type = "Leave", expectedEditedAt = _createdAt };
            (await http.PostAsJsonAsync(DepartureUrl, leave)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            await database.Context.Members.Where(x => x.PlayerId == leader)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.JoinState, Member.EJoinState.None));
            (await http.PostAsJsonAsync(DepartureUrl, leave)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await http.PostAsJsonAsync(ModerationUrl, new { type = "Ban", expectedEditedAt = _createdAt }))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);

            AsPlayer(http, _applicant);
            foreach (var type in new[] { "Leave", "Withdraw" })
                (await http.PostAsJsonAsync(DepartureUrl, new { type, expectedEditedAt = _transitionAt }))
                    .StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        });
    }
}