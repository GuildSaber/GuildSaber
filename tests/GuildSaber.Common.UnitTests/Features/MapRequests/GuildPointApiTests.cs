extern alias Client;
using System.Collections.Concurrent;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using ClientPoint = Client::GuildSaber.Api.Features.Guilds.Points.Http.PointResponses.Point;
using ClientPointInfo = Client::GuildSaber.Api.Features.Guilds.Points.Http.PointResponses.PointInfo;
using CreatePoint = Client::GuildSaber.Api.Features.Guilds.Points.Http.PointRequests.CreatePoint;
using PointCurveRequests = Client::GuildSaber.Api.Features.PointCurves.Http.PointCurveRequests;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string PointsUrl = "guilds/1/points";

    private sealed class PointRefreshQueue(TestDatabase database) : IHeavyBackgroundTaskQueue
    {
        public ConcurrentQueue<Func<CancellationToken, ValueTask>> Jobs { get; } = new();

        public async ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem, CancellationToken token = default)
        {
            await using var reader = database.CreateContext();

            (await reader.Contexts.AnyAsync(x => x.Points.Any(), token))
                .Should().BeTrue("a worker must see the saved point and its contexts when a job is queued");
            Jobs.Enqueue(workItem);
        }

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static CreatePoint GuildPoint(params ContextId[] contexts)
        => new(new ClientPointInfo("AP", "Accuracy points"), new PointCurveRequests.UpdateSettings(
            [new PointCurveRequests.Sample(32, 100), new PointCurveRequests.Sample(0, 100)],
            [new PointCurveRequests.Sample(1, 1), new PointCurveRequests.Sample(0, 0)], 0.25,
            new PointCurveRequests.Policy.ScoreDerivedMapCurve([0.8, 0.6])), contexts);

    [Test]
    public async Task CreateGuildPoint_ShouldRequireLeadershipAndRejectInvalidCurvesAndContexts()
    {
        await using var database = await TestDatabase.CreateAsync();
        var foreign = AddForeignContextAndRankingTeamMember(database);
        var queue = new PointRefreshQueue(database);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var point = GuildPoint(_source);

            (await http.PostAsJsonAsync(PointsUrl, point)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            (await http.PostAsJsonAsync(PointsUrl, point)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

            AsPlayer(http, new PlayerId(1));
            CreatePoint[] invalid =
            [
                point with { Info = null! },
                point with { Info = new ClientPointInfo(null!, "Missing name") },
                point with { Info = new ClientPointInfo("AP", null!) },
                point with { CurveSettings = null! },
                point with { ContextIds = null! },
                point with { Info = new ClientPointInfo("X", "Bad name") },
                point with { Info = new ClientPointInfo("XX", " ") },
                point with { Info = new ClientPointInfo("A\0B", "Invalid character") },
                point with { CurveSettings = point.CurveSettings with { DifficultyCurve = [] } },
                point with { CurveSettings = point.CurveSettings with { AccuracyBonusRatio = -1 } },
                point with
                {
                    // A single pass fits in a float but two weighted passes would overflow member totals.
                    CurveSettings = point.CurveSettings with
                    {
                        DifficultyCurve =
                        [new PointCurveRequests.Sample(32, 2e38), new PointCurveRequests.Sample(0, 2e38)]
                    }
                },
                GuildPoint(), GuildPoint(_source, _source), GuildPoint(_source, foreign), GuildPoint(new ContextId(99))
            ];

            foreach (var request in invalid)
            {
                using var response = await http.PostAsJsonAsync(PointsUrl, request);

                response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            }

            using var missing = await http.PostAsJsonAsync(PointsUrl, new { point.Info, point.ContextIds });

            missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await database.Context.Points.AnyAsync()).Should().BeFalse();
            queue.Jobs.Should().BeEmpty();
        }, heavyQueue: queue);
    }

    [Test]
    public async Task CreateGuildPoint_ShouldReturnItsLocationAndExposeTheAssignedContextsAndSettings()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var request = GuildPoint(_target, _source) with
            {
                Info = new ClientPointInfo("  CP ", " Accuracy points ")
            };

            AsPlayer(http, new PlayerId(1));
            using var missing = await http.PostAsJsonAsync("guilds/2/points", request);
            using var response = await http.PostAsJsonAsync(PointsUrl, request);

            missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
            response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            var point = (await response.Content.ReadFromJsonAsync<ClientPoint>())!;

            response.Headers.Location.Should().Be(new Uri(http.BaseAddress!, $"{PointsUrl}/{point.Id}"));
            point.GuildId.Should().Be(_guild);
            point.Info.Should().Be(new ClientPointInfo("CP", "Accuracy points"));
            point.ContextIds.Should().Equal(_source, _target);
            point.CurveSettings.Should().BeEquivalentTo(request.CurveSettings);

            var saved = await database.Context.Points.SingleAsync();

            saved.WeightingSettings.Should().Be(WeightingSettings.Default);
            saved.ModifierValues.Should().Be(default(ModifierValues));

            var literal = GuildPoint(_source) with { Info = new ClientPointInfo("C%", "Literal percent") };
            var additional = (await client.Guilds.CreatePointAsync(_guild, literal)).Value!;

            http.DefaultRequestHeaders.Remove("X-Test-Player");
            (await client.Guilds.GetPointAsync(_guild, point.Id)).Value.Should().BeEquivalentTo(point);
            (await client.Guilds.GetPointAsync(new GuildId(2), point.Id)).Value.Should().BeNull();
            var settings = (await client.PointCurves.GetSettingsAsync(_guild, point.Id)).Value;
            var guild = (await client.Guilds.GetExtendedByIdAsync(_guild)).Value!;

            settings.Should().BeEquivalentTo(point.CurveSettings);
            guild.PointsLite.Should().ContainSingle(x => x.Id == point.Id && x.Name == point.Info.Name)
                .Which.GuildContextId.Should().Be(new ContextId(0));
            guild.Contexts.Single(x => x.Id == _source).PointIds.Should().BeEquivalentTo([point.Id, additional.Id]);
            guild.Contexts.Single(x => x.Id == _target).PointIds.Should().Equal(point.Id);
        }, manager: true);
    }

    [Test]
    public async Task CreateGuildPoint_ShouldOnlySaveAndQueueOneOfTwoCompetingNames()
    {
        await using var database = await TestDatabase.CreateAsync();
        var queue = new PointRefreshQueue(database);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var request = GuildPoint(_source);
            var duplicate = GuildPoint(_target) with { Info = new ClientPointInfo(" ap ", "Same name") };

            AsPlayer(http, new PlayerId(1));
            var first = http.PostAsJsonAsync(PointsUrl, request);
            using var second = await http.PostAsJsonAsync(PointsUrl, duplicate);
            using var result = await first;

            new[] { result.StatusCode, second.StatusCode }.Should().BeEquivalentTo(
                [HttpStatusCode.Created, HttpStatusCode.Conflict]);
            (await database.Context.Points.CountAsync()).Should().Be(1);
            (await database.Context.Contexts.CountAsync(x => x.Points.Any())).Should().Be(1);
            queue.Jobs.Should().ContainSingle();
        }, heavyQueue: queue);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CreateGuildPoint_ShouldRankExistingPlaysAndRefreshMemberProgressAfterCommit(bool restart)
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var player = new PlayerId(1);
        var queue = new PointRefreshQueue(database);

        db.ContextMembers.AddRange(
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = player },
            new ContextMember { GuildId = _guild, ContextId = _target, PlayerId = player });

        await RunApiAsync(database, async (client, _) =>
        {
            AsPlayer(client.HttpClient, player);
            await AcceptSourceAsync(client, new MapProposalId(1));
            db.Scores.Add(new BeatLeaderScore
            {
                PlayerId = player, SongDifficultyId = new SongDifficulty.SongDifficultyId(1), BeatLeaderScoreId = null,
                BaseScore = BaseScore.CreateUnsafe(92).Value, Modifiers = default, SetAt = _createdAt,
                MaxCombo = 1, IsFullCombo = true, MissedNotes = 0, BadCuts = 0, Statistics = null
            });
            await db.SaveChangesAsync();

            var point = (await client.Guilds.CreatePointAsync(_guild, GuildPoint(_source))).Value!;
            var source = (await client.Guilds.GetContextAsync(_guild, _source)).Value!.Value;
            var target = (await client.Guilds.GetContextAsync(_guild, _target)).Value!.Value;
            var guild = (await client.Guilds.GetExtendedByIdAsync(_guild)).Value!;

            guild.PointsLite.Should().ContainSingle(x => x.Id == point.Id)
                .Which.GuildContextId.Should().Be(_source);
            source.PointIds.Should().Equal(point.Id);
            target.PointIds.Should().BeEmpty();
            (await db.RankedScores.AnyAsync()).Should().BeFalse();

            if (restart)
            {
                queue.Jobs.Clear();
                (await client.PointCurves.UpdateSettingsAsync(_guild, point.Id, GuildPoint(_source).CurveSettings))
                    .IsSuccess.Should().BeTrue();
            }

            var job = queue.Jobs.Should().ContainSingle().Which;

            await job(CancellationToken.None);
            var score = await db.PointGivingRankedScores.SingleAsync();
            var stat = await db.MemberPointStats.SingleAsync(x => x.CategoryId == null);

            score.ContextId.Should().Be(_source);
            score.PointId.Should().Be(point.Id);
            score.Rank.Should().Be(1);
            ((float)score.RawPoints).Should().Be(125);
            (await db.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.8);
            stat.PassCount.Should().Be(1);
            stat.Points.Should().Be(125);
            (await db.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
        }, heavyQueue: queue);
    }
}