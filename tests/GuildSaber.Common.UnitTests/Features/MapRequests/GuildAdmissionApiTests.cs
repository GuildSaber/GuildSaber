extern alias Client;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using GuildRequirements = Client::GuildSaber.Api.Features.Guilds.Http.GuildResponses.GuildRequirements;
using SetGuildAdmission = Client::GuildSaber.Api.Features.Guilds.Http.GuildRequests.SetGuildAdmission;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string AdmissionUrl = "guilds/1/admission";

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuildAdmission_ShouldAllowScoreSaberOnlyPlayersWithoutCallingBeatLeader(bool requireSubmission)
    {
        await using var database = await TestDatabase.CreateAsync();
        var handler = new RatingHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var profile = new HttpClient(handler) { BaseAddress = new Uri("https://beatleader.test/") };

        await RunApiAsync(database, async (client, queue) =>
        {
            var db = database.Context;
            var native = ScoreSaberNativeId.TryCreate(9151344419390780414).Value;

            await db.Players
                .Where(x => x.Id == _applicant)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native)
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)native));
            await db.Guilds.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Requirements.RequireSubmission, requireSubmission)
                .SetProperty(x => x.Requirements.AccountAgeUnix, 0));

            var http = client.HttpClient;

            AsPlayer(http, _applicant);
            using var response = await http.PostAsync(MembersUrl, null);

            response.StatusCode.Should().Be(requireSubmission ? HttpStatusCode.Accepted : HttpStatusCode.OK);
            (await db.GuildApplications.AnyAsync(x => x.PlayerId == _applicant)).Should().Be(requireSubmission);
            (await db.ContextMembers.CountAsync(x => x.PlayerId == _applicant)).Should().Be(requireSubmission ? 0 : 2);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            queue.Count.Should().Be(requireSubmission ? 0 : 1);
            handler.RequestCount.Should().Be(0);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildAdmission_ShouldRequireAnExplicitBeatLeaderLinkForStatsEvenWithSteam()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, queue) =>
        {
            var db = database.Context;
            var steamId = SteamId.TryCreate(76561198126131670).Value;
            var scoreSaberId = ScoreSaberId.TryCreate(steamId).Value;

            await db.Players
                .Where(x => x.Id == _applicant)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LinkedAccounts.SteamId, steamId)
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberId, scoreSaberId));

            var original = (await db.Guilds.SingleAsync()).Requirements;
            var rules = new[]
            {
                original with { MinRank = 100 }, original with { MaxRank = 1 },
                original with { MinPP = 1 }, original with { MaxPP = 100 },
                original with { MinPlayCount = 1 }, original with { AccountAgeUnix = 1, RequireSubmission = true }
            };

            var http = client.HttpClient;

            AsPlayer(http, _applicant);
            foreach (var requirements in rules)
            {
                await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements, requirements));
                using var rejected = await http.PostAsync(MembersUrl, null);

                rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());

                problem.RootElement.GetProperty("errors").GetProperty("beatLeaderId")[0].GetString()
                    .Should().Contain("Link a BeatLeader account");
            }

            (await db.Members.AnyAsync(x => x.PlayerId == _applicant)).Should().BeFalse();
            (await db.GuildApplications.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        });
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuildAdmission_ShouldRequireScoreStatsOnlyForPlayCountAndFirstScoreAge(bool omitStats)
    {
        await using var database = await TestDatabase.CreateAsync();
        var handler = new RatingHandler(_
            => BeatLeaderProfileResponse.WithoutStats("76561198126131670", null, omitStats));
        using var profile = new HttpClient(handler) { BaseAddress = new Uri("https://beatleader.test/") };

        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var db = database.Context;

            await ConfigureAdmissionAsync(database, requireSubmission: false);
            AsPlayer(http, _applicant);

            var requirements = (await db.Guilds.SingleAsync()).Requirements;

            foreach (var rule in new[]
                     {
                         requirements with { MinPlayCount = 1 }, requirements with { AccountAgeUnix = 1 }
                     })
            {
                await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements, rule));
                using var response = await http.PostAsync(MembersUrl, null);

                response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            }

            (await db.Members.AnyAsync(x => x.PlayerId == _applicant)).Should().BeFalse();
            queue.Count.Should().Be(0);

            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements,
                requirements with { MinRank = 50, MinPP = 101 }));
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 100));
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            queue.Count.Should().Be(1);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildAdmission_ShouldRecheckNewStatsRequirementsAfterWaitingForTheGuildLock()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, queue) =>
        {
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            var db = database.Context;
            var http = client.HttpClient;

            AsPlayer(http, _applicant);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;

            await using var transaction = await db.Database.BeginTransactionAsync(token);

            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 100), token);
            var join = http.PostAsync(MembersUrl, null, token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, join, token);
            await transaction.CommitAsync(token);

            using var rejected = await join;

            rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(token));

            problem.RootElement.GetProperty("errors").GetProperty("requirements")[0].GetString()
                .Should().Contain("requirements changed");
            (await db.Members.AnyAsync(x => x.PlayerId == _applicant, token)).Should().BeFalse();
            queue.Count.Should().Be(0);
        });
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuildAdmission_ShouldRecheckBeatLeaderOwnershipAfterWaitingForTheGuildLock(bool changeBeatLeader)
    {
        await using var database = await TestDatabase.CreateAsync();
        const string steam = "76561198126131670";
        var links = new { steamId = steam, questId = "711", oculusPCId = "" };
        var handler = new RatingHandler(_ => BeatLeaderProfileResponse.Create(steam, links));
        using var profile = new HttpClient(handler) { BaseAddress = new Uri("https://beatleader.test/") };

        await RunApiAsync(database, async (client, queue) =>
        {
            var db = database.Context;
            var quest = BeatLeaderId.TryParse(links.questId).Value;
            var steamId = SteamId.TryParse(steam).Value;
            var applicant = db.Players.Where(x => x.Id == _applicant);

            await applicant.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LinkedAccounts.BeatLeaderId, quest)
                .SetProperty(x => x.LinkedAccounts.SteamId, steamId));
            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 100));

            var http = client.HttpClient;

            AsPlayer(http, _applicant);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;
            await using var transaction = await db.Database.BeginTransactionAsync(token);

            await db.Guilds.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 99), token);
            var join = http.PostAsync(MembersUrl, null, token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, join, token);
            handler.RequestUri!.AbsolutePath.Should().Be("/player/711");

            var replacement = BeatLeaderId.TryParse("712").Value;

            await applicant.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LinkedAccounts.BeatLeaderId, changeBeatLeader ? replacement : quest)
                .SetProperty(x => x.LinkedAccounts.SteamId, changeBeatLeader ? steamId : null), token);
            await transaction.CommitAsync(token);

            using var rejected = await join;

            rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(token));

            problem.RootElement.GetProperty("errors").GetProperty("beatLeaderId")[0].GetString()
                .Should().Contain("verify your BeatLeader account");
            (await db.Members.AnyAsync(x => x.PlayerId == _applicant, token)).Should().BeFalse();
            (await db.GuildApplications.AnyAsync(token)).Should().BeFalse();
            queue.Count.Should().Be(0);

            await applicant.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LinkedAccounts.BeatLeaderId, quest)
                .SetProperty(x => x.LinkedAccounts.SteamId, steamId), token);
            using var accepted = await http.PostAsync(MembersUrl, null, token);

            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
            queue.Count.Should().Be(1);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildAdmission_ShouldRestrictWritesAndRejectInvalidLimits()
    {
        await using var database = await TestDatabase.CreateAsync();
        database.Context.Members.Add(CreateJoinedMember(_applicant, Member.EPermission.MemberTeam));
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var original = (await client.Guilds.GetByIdAsync(_guild)).Value!.Requirements;
            var change = new SetGuildAdmission(original, original with { RequireSubmission = true });
            (await http.PutAsJsonAsync(AdmissionUrl, change)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            (await http.PutAsJsonAsync(AdmissionUrl, change)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            AsPlayer(http, new PlayerId(1));
            (await http.PutAsJsonAsync("guilds/2/admission", change)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            object[] invalid =
            [
                new { change.Expected }, new { change.Requirements }, new { change.Expected, requirements = new { } },
                change with { Requirements = original with { MinRank = 0 } },
                change with { Requirements = original with { MaxRank = 51, MinRank = 50 } },
                change with { Requirements = original with { MinPP = 100, MaxPP = 99 } },
                change with { Requirements = original with { MinPlayCount = -1 } },
                change with { Requirements = original with { AccountAgeUnix = -1 } }
            ];
            foreach (var request in invalid)
                (await http.PutAsJsonAsync(AdmissionUrl, request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            using var invalidMaximums = await http.PutAsJsonAsync(AdmissionUrl,
                change with { Requirements = original with { MaxRank = 0, MaxPP = -1 } });
            invalidMaximums.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await invalidMaximums.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("errors").EnumerateObject().Select(x => x.Name)
                .Should().BeEquivalentTo("maxRank", "maxPP");
            (await client.Guilds.GetByIdAsync(_guild)).Value!.Requirements.Should().Be(original);
        });
    }

    [Test]
    public async Task GuildAdmission_ShouldReportMissingRankOnceAndTreatZeroAgeAsDisabled()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile(rank: 0);
        await RunApiAsync(database, async (client, _) =>
        {
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            var guilds = client.Guilds;
            var http = client.HttpClient;
            var leader = new PlayerId(1);
            AsPlayer(http, leader);
            var original = (await guilds.GetByIdAsync(_guild)).Value!.Requirements;
            var rules = original with { MaxRank = 1, MinRank = 100, AccountAgeUnix = 86400 };
            (await guilds.SetAdmissionAsync(_guild, new SetGuildAdmission(original, rules))).IsSuccess.Should()
                .BeTrue();
            AsPlayer(http, _applicant);
            var rejected = await http.PostAsync(MembersUrl, null);
            rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("errors").EnumerateObject().Select(x => x.Name)
                .Should().BeEquivalentTo("rank", "accountAgeUnix");

            AsPlayer(http, leader);
            (await guilds.SetAdmissionAsync(_guild, new SetGuildAdmission(rules, original with { AccountAgeUnix = 0 })))
                .IsSuccess.Should().BeTrue();
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }, beatLeader: new BeatLeaderApi(profile));
    }

    [Test]
    public async Task GuildAdmission_ShouldRejectStaleSettingsAndOnlyAffectFutureJoins()
    {
        await using var database = await TestDatabase.CreateAsync();
        const int day = 86400;
        using var profile = CreateApplicantProfile((int)_transitionAt.ToUnixTimeSeconds() - day);
        await RunApiAsync(database, async (client, queue) =>
        {
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            var guilds = client.Guilds;
            var http = client.HttpClient;
            var leader = new PlayerId(1);
            AsPlayer(http, leader);
            var original = (await guilds.GetByIdAsync(_guild)).Value!;
            var rules = new GuildRequirements(true, MinRank: 49, MaxRank: 1, MinPP: 101, MaxPP: 200,
                MinPlayCount: 1, AccountAgeUnix: day + 1);
            var update = new SetGuildAdmission(original.Requirements, rules);
            (await guilds.SetAdmissionAsync(_guild, update)).IsSuccess.Should().BeTrue();
            (await guilds.GetByIdAsync(_guild)).Value.Should().Be(original with { Requirements = rules });
            (await http.PutAsJsonAsync(AdmissionUrl, update)).StatusCode.Should().Be(HttpStatusCode.Conflict);

            AsPlayer(http, _applicant);
            var rejected = await http.PostAsync(MembersUrl, null);
            rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("errors").EnumerateObject().Select(x => x.Name)
                .Should().BeEquivalentTo("minRank", "minPP", "minPlayCount", "accountAgeUnix");
            (await database.Context.GuildApplications.AnyAsync()).Should().BeFalse();

            AsPlayer(http, leader);
            var inclusive = rules with
            {
                MinRank = 50, MaxRank = 50, MinPP = 100, MaxPP = 100,
                MinPlayCount = null, AccountAgeUnix = day
            };
            (await guilds.SetAdmissionAsync(_guild, new SetGuildAdmission(rules, inclusive))).IsSuccess.Should()
                .BeTrue();
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.Accepted);

            AsPlayer(http, leader);
            (await guilds.SetAdmissionAsync(_guild, new SetGuildAdmission(inclusive, original.Requirements)))
                .IsSuccess.Should().BeTrue();
            (await guilds.GetByIdAsync(_guild)).Value.Should().Be(original);
            (await guilds.GetApplicationsAsync(_guild)).Value.Data.Single().PlayerId.Should().Be(_applicant);
            (await database.Context.ContextMembers.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        }, beatLeader: new BeatLeaderApi(profile));
    }
}