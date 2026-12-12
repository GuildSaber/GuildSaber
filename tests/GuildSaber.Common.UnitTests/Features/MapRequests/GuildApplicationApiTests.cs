extern alias Client;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.GuildStats.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using MemberResponses = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;
using Review = Client::GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests.ReviewGuildApplication;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string MembersUrl = "guilds/1/members";
    private const string ApplicationsUrl = "guilds/1/applications";
    private static readonly PlayerId _applicant = new(2);

    [Test]
    public async Task GuildApplication_ShouldKeepPendingMembershipAndIntroductionPrivate()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            await ConfigureAdmissionAsync(database, requireSubmission: true);
            await db.Members.ExecuteUpdateAsync(setters
                => setters.SetProperty(x => x.JoinState, Member.EJoinState.None));

            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            foreach (var introduction in new[] { new string('a', 1001), "invalid\0text" })
                (await http.PostAsJsonAsync(MembersUrl, new { introduction })).StatusCode.Should()
                    .Be(HttpStatusCode.BadRequest);

            const string note = "I play every weekend";
            using var submitted = await http.PostAsJsonAsync(MembersUrl, new { introduction = $"  {note} " });
            submitted.StatusCode.Should().Be(HttpStatusCode.Accepted, await submitted.Content.ReadAsStringAsync());
            (await http.GetAsync(submitted.Headers.Location)).StatusCode.Should().Be(HttpStatusCode.OK);
            var own = (await client.Players.GetExtendedAtMeAsync()).Value!;
            own.Members.Single().JoinState.Should().Be(MemberResponses.EJoinState.Requested);
            own.Members.Single().GuildName.Should().Be("Test Guild");
            var application = await db.GuildApplications.SingleAsync();
            var reviewUrl = $"{ApplicationsUrl}/{application.Id}/review";
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await http.PostAsJsonAsync(reviewUrl, new { accept = true })).StatusCode.Should()
                .Be(HttpStatusCode.Forbidden);
            (await db.ContextMembers.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);

            http.DefaultRequestHeaders.Remove("X-Test-Player");
            (await http.GetAsync($"{MembersUrl}/2")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            var members = await http.GetFromJsonAsync<PagedList<JsonElement>>(MembersUrl);
            members.TotalCount.Should().Be(1);
            members.Data.Single().GetProperty("playerId").GetInt32().Should().Be(1);
            var stats = await http.GetFromJsonAsync<GuildStatsResponses.GuildStatsResponse>("guilds/1/stats");
            stats.MemberCount.Should().Be(1);
            var other = (await client.Players.GetExtendedByIdAsync(_applicant)).Value!;
            other.Members.Should().BeEmpty();

            AsPlayer(http, new PlayerId(1));
            using var queueResponse = await http.GetAsync(ApplicationsUrl);
            queueResponse.Headers.CacheControl!.NoStore.Should().BeTrue();
            var pending = (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single();
            pending.Id.Should().Be(application.Id);
            pending.PlayerName.Should().Be("Community member");
            pending.Introduction.Should().Be(note);
            pending.SubmittedAt.Should().Be(_transitionAt);
            (await http.PostAsJsonAsync(reviewUrl, new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await http.PostAsJsonAsync(reviewUrl, new { accept = true, reason = "Invalid" })).StatusCode.Should()
                .Be(HttpStatusCode.BadRequest);
            (await http.PostAsJsonAsync(reviewUrl, new { accept = false, reason = new string('x', 1001) }))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildApplication_ShouldNotifyOncePerDecisionAndAllowImmediateReapplication()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            var reviewer = new PlayerId(1);
            await ConfigureAdmissionAsync(database, requireSubmission: true);
            await db.Members.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Permissions,
                Member.EPermission.MemberTeam | Member.EPermission.ScoringTeam));

            AsPlayer(http, _applicant);
            var submissions = await Task.WhenAll(http.PostAsync(MembersUrl, null), http.PostAsync(MembersUrl, null));
            submissions.Select(x => x.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.Accepted, HttpStatusCode.Conflict]);

            AsPlayer(http, reviewer);
            var first = (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single();
            first.Introduction.Should().BeNull();
            const string reason = "Please update your profile.";
            (await client.Guilds.ReviewApplicationAsync(_guild, first.Id, new Review(false, reason)))
                .IsSuccess.Should().BeTrue();
            (await client.Guilds.GetApplicationsAsync(_guild)).Value.TotalCount.Should().Be(0);
            (await db.ContextMembers.AnyAsync()).Should().BeFalse();
            (await db.GuildApplications.SingleAsync()).ReviewedById.Should().Be(reviewer);
            queue.Count.Should().Be(0);

            AsPlayer(http, _applicant);
            var refused = (await client.Notifications.GetAsync()).Value.Data.Single();
            refused.Kind.Should().Be(NotificationKind.GuildApplicationRefused);
            refused.GuildId.Should().Be(_guild);
            refused.Reason.Should().Be(reason);
            var own = (await client.Players.GetExtendedAtMeAsync()).Value!;
            own.Members.Single().JoinState.Should().Be(MemberResponses.EJoinState.Refused);
            (await http.PostAsJsonAsync(MembersUrl, new { introduction = "Updated!" })).StatusCode.Should()
                .Be(HttpStatusCode.Accepted);

            AsPlayer(http, reviewer);
            var second = (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single();
            second.Id.Should().NotBe(first.Id);
            second.Introduction.Should().Be("Updated!");
            var stale = await client.Guilds.ReviewApplicationAsync(_guild, first.Id, new Review(true));
            stale.Error.Should().Contain("no longer pending");
            var reviewUrl = $"{ApplicationsUrl}/{second.Id}/review";
            // Older pending applications can retain team permissions. Approval only grants membership.
            await db.Members.Where(x => x.PlayerId == _applicant)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Permissions, Member.EPermission.MemberTeam));
            var decisions = await Task.WhenAll(http.PostAsJsonAsync(reviewUrl, new { accept = true }),
                http.PostAsJsonAsync(reviewUrl, new { accept = true }));
            decisions.Select(x => x.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
            (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Should().BeEmpty();
            (await db.ContextMembers.Where(x => x.PlayerId == _applicant).CountAsync()).Should().Be(2);
            var admitted = await db.Members.SingleAsync(x => x.PlayerId == _applicant);
            admitted.JoinState.Should().Be(Member.EJoinState.Joined);
            admitted.Permissions.Should().Be(Member.EPermission.None);
            queue.Count.Should().Be(1);

            // The applicant's cached permissions predate admission. The first request must see their new role.
            await db.Members.Where(x => x.PlayerId == _applicant)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Permissions, Member.EPermission.MemberTeam));
            AsPlayer(http, _applicant);
            (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);
            var messages = (await client.Notifications.GetAsync()).Value.Data;
            messages.Should().HaveCount(2);
            messages[0].Kind.Should().Be(NotificationKind.GuildApplicationAccepted);
            messages[0].Reason.Should().BeNull();
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildApplication_ShouldDenyInactiveReviewersDespiteRetainedPermissions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            await db.Members.ExecuteUpdateAsync(setters
                => setters.SetProperty(x => x.JoinState, Member.EJoinState.Banned));
            db.Members.Add(new Member
            {
                GuildId = _guild, PlayerId = _applicant, CreatedAt = _createdAt, EditedAt = _createdAt,
                JoinState = Member.EJoinState.Requested, Permissions = Member.EPermission.MemberTeam, Priority = 1
            });
            var application = new GuildApplication
            {
                Id = new GuildApplicationId(Guid.CreateVersion7()), GuildId = _guild,
                PlayerId = _applicant, SubmittedAt = _createdAt
            };
            db.GuildApplications.Add(application);
            await db.SaveChangesAsync();

            foreach (var player in new[] { new PlayerId(1), _applicant })
            {
                AsPlayer(http, player);
                (await http.GetAsync(ApplicationsUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
                (await http.PostAsJsonAsync($"{ApplicationsUrl}/{application.Id}/review", new { accept = true }))
                    .StatusCode.Should().Be(HttpStatusCode.Forbidden);
            }

            (await db.GuildApplications.SingleAsync()).ReviewedAt.Should().BeNull();
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
        });
    }

    [Test]
    public async Task GuildApplication_ShouldScopeManagerReviewsAndRejectBannedApplicants()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            await ConfigureAdmissionAsync(database, requireSubmission: true);

            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
            AsPlayer(http, new PlayerId(1));
            var first = (await client.Guilds.GetApplicationsAsync(_guild)).Value.Data.Single();
            (await http.PostAsJsonAsync($"guilds/2/applications/{first.Id}/review", new { accept = true }))
                .StatusCode.Should().Be(HttpStatusCode.NotFound);

            await db.Members.ExecuteUpdateAsync(setters
                => setters.SetProperty(x => x.JoinState, Member.EJoinState.Banned));
            (await http.PostAsJsonAsync($"{ApplicationsUrl}/{first.Id}/review", new { accept = true }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
            (await db.ContextMembers.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        }, manager: true, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildApplication_ShouldPreserveRequirementsAndImmediateAdmissionForOpenGuilds()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var db = database.Context;
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            var prior = CreateJoinedMember(_applicant, Member.EPermission.MemberTeam);
            prior.JoinState = Member.EJoinState.Refused;
            db.Members.Add(prior);
            await db.SaveChangesAsync();
            AsPlayer(http, _applicant);
            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 200));
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 50));
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await db.Members.AsNoTracking().SingleAsync(x => x.PlayerId == _applicant))
                .Permissions.Should().Be(Member.EPermission.None);
            (await db.ContextMembers.CountAsync(x => x.PlayerId == _applicant)).Should().Be(2);
            (await db.GuildApplications.AnyAsync()).Should().BeFalse();
            (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(1);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildApplication_ShouldDistinguishAMissingProfileFromBeatLeaderBeingUnavailable()
    {
        await using var database = await TestDatabase.CreateAsync();
        var attempt = 0;
        using var profile = new HttpClient(new RatingHandler(_ => ++attempt switch
        {
            1 => new HttpResponseMessage(HttpStatusCode.NotFound),
            2 => new HttpResponseMessage(HttpStatusCode.BadGateway),
            _ => throw new HttpRequestException("Connection failed.")
        })) { BaseAddress = new Uri("https://beatleader.test/") };
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            await ConfigureAdmissionAsync(database, requireSubmission: true);
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);

            (await database.Context.Members.AnyAsync(x => x.PlayerId == _applicant)).Should().BeFalse();
            (await database.Context.GuildApplications.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    private static void AsPlayer(HttpClient http, PlayerId player)
    {
        http.DefaultRequestHeaders.Remove("X-Test-Player");
        http.DefaultRequestHeaders.Add("X-Test-Player", player.ToString());
    }

    private static async Task ConfigureAdmissionAsync(TestDatabase database, bool requireSubmission)
    {
        var db = database.Context;
        await db.Guilds.ExecuteUpdateAsync(setters =>
            setters.SetProperty(x => x.Requirements.RequireSubmission, requireSubmission));
        var steamId = SteamId.TryCreate(76561198126131670).Value;
        await db.Players.Where(x => x.Id == _applicant)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, steamId));
    }

    private static HttpClient CreateApplicantProfile(int firstScoreTime = 0, int rank = 50)
        => new(new RatingHandler(_ => JsonResponse($$"""
                                                     {
                                                       "id": "76561198126131670", "name": "Community member", "platform": "Steam", "avatar": "", "country": "",
                                                       "bot": false, "pp": 100, "rank": {{rank}}, "countryRank": 1, "banned": false, "inactive": false,
                                                       "banDescription": null, "externalProfileUrl": "", "linkedIds": null,
                                                       "scoreStats": {
                                                         "id": 1, "totalScore": 0, "totalUnrankedScore": 0, "totalRankedScore": 0, "firstScoreTime": {{firstScoreTime}},
                                                         "firstUnrankedScoreTime": 0, "firstRankedScoreTime": 0, "lastScoreTime": 0, "lastUnrankedScoreTime": 0,
                                                         "lastRankedScoreTime": 0, "averageRankedAccuracy": 0, "averageWeightedRankedAccuracy": 0,
                                                         "averageUnrankedAccuracy": 0, "averageAccuracy": 0, "medianRankedAccuracy": 0, "medianAccuracy": 0,
                                                         "topRankedAccuracy": 0, "topUnrankedAccuracy": 0, "topAccuracy": 0, "topPp": 0, "rankedPlayCount": 0,
                                                         "unrankedPlayCount": 0, "totalPlayCount": 0, "averageRankedRank": 0, "averageWeightedRankedRank": 0,
                                                         "averageUnrankedRank": 0, "averageRank": 0, "topPlatform": "Steam", "topHMD": 0
                                                       }
                                                     }
                                                     """))) { BaseAddress = new Uri("https://beatleader.test/") };
}