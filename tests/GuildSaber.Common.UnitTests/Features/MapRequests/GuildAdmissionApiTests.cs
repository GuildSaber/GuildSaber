extern alias Client;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using GuildRequirements = Client::GuildSaber.Api.Features.Guilds.Http.GuildResponses.GuildRequirements;
using SetGuildAdmission = Client::GuildSaber.Api.Features.Guilds.Http.GuildRequests.SetGuildAdmission;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string AdmissionUrl = "guilds/1/admission";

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