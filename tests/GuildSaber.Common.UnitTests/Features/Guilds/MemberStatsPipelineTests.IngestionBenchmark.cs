using System.Data.Common;
using System.Diagnostics;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Color = System.Drawing.Color;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static readonly DateTimeOffset _ingestionTime = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; set; }

        public override DbCommand CommandInitialized(CommandEndEventData eventData, DbCommand result)
        {
            Count++;
            return result;
        }
    }

    [Test]
    public async Task BenchmarkScoreIngestion()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        for (var iteration = 0; iteration <= 3; iteration++)
            await MeasureIngestionAsync(iteration);
    }

    private static BeatLeaderId IngestionAccount(int player)
        => BeatLeaderId.TryCreate(76561198126131669UL + (uint)player).Value;

    private static async Task SeedIngestionAsync(
        PointCurveTestDatabase database, int count, int players, bool deriveCurves = false)
    {
        var db = database.Context;

        await PointCurveTestDatabase.AddMapsAsync(db, count);
        for (var player = 1; player <= players; player++)
        {
            var id = new PlayerId(player);
            var linked = IngestionAccount(player);

            if (player > 1) await database.AddPlayerAsync(player);
            await db.Players
                .Where(x => x.Id == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked));
        }

        var context = await db.Contexts
            .AsTracking()
            .Include(x => x.Points)
            .SingleAsync();
        var cap = context.Points.Single();

        cap.WeightingSettings = WeightingSettings.Default;
        context.Points.Add(new Point
        {
            GuildId = context.GuildId, Info = PointInfo.TryCreate("CPP", "Pass points").Value,
            CurveSettings = cap.CurveSettings with { AccuracyBonusRatio = 0 },
            WeightingSettings = WeightingSettings.Default
        });

        if (deriveCurves)
        {
            cap.CurveSettings.MapCurvePolicy = PointCurvePolicy.ScoreDerivedMapCurve;
            cap.CurveSettings.RunnerUpRewardFractions = [0.8, 0.6];
        }

        db.Achievements.Add(new DiffStarAchievement(default, context.Id, new AchievementInfo("Pass XP", Color.White),
            default, default, DifficultyStar.CreateUnsafe(0), (uint)count) { PerPassXp = Xp.TryCreate(10).Value });

        for (var level = 1; level <= 50; level++)
            db.Achievements.Add(new XpThresholdAchievement(default, context.Id,
                new AchievementInfo($"Level {level}", Color.White), default, default, Xp.TryCreate(level * 20).Value));

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static HttpClient IngestionClient(int count, params int[] baseScores)
    {
        var histories = Enumerable.Range(1, baseScores.Length)
            .ToDictionary(player => $"/player/{IngestionAccount(player)}/scores", player => Enumerable.Range(1, count)
                .Select(i => PlayerScore(IngestionAccount(player), BLLeaderboardId.TryCreate($"map{i}").Value,
                    _ingestionTime.AddSeconds(i), (player - 1) * count + i, baseScores[player - 1], 1))
                .ToArray());

        return new HttpClient(new ScoreHandler((uri, _) => Task.FromResult(Respond(uri))))
        {
            BaseAddress = new Uri("https://beatleader.test/")
        };

        HttpResponseMessage Respond(Uri uri)
        {
            if (uri.Host == "cdn.scorestats.beatleader.com") return ScoreStatisticsResponse();
            if (!uri.Query.StartsWith("?page=1&", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    metadata = new { itemsPerPage = count, page = 1, total = count }, data = histories[uri.AbsolutePath]
                })
            };
        }
    }

    private static async Task MeasureIngestionAsync(int iteration)
    {
        const int count = 100;
        var player = new PlayerId(1);
        var livePlayer = new PlayerId(2);
        var linked = IngestionAccount(1);
        var live = IngestionAccount(2);
        await using var database = await PointCurveTestDatabase.CreateAsync(pooling: true);
        var db = database.Context;

        await SeedIngestionAsync(database, count, players: 2);

        using var http = IngestionClient(count, 800);
        var commands = new CommandCounter();
        await using var provider = Services(database, commands, http);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var history = services.GetRequiredService<PlayerScoresPipeline>();
        var scores = services.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var points = services.GetRequiredService<MemberPointStatsPipeline>();
        var achievements = services.GetRequiredService<MemberAchievementStatsPipeline>();

        await MeasureAsync("history", () => history.ImportBeatLeaderScoresAsync(player, linked, default));
        await VerifyIngestionAsync(db, player, count, 120);
        await MeasureAsync("replay", () => history.ImportBeatLeaderScoresAsync(player, linked, default));
        await VerifyIngestionAsync(db, player, count, 120);
        await MeasureAsync("recalculate", () => history.RecalculatePlayerScoresAsync(player, default));
        await VerifyIngestionAsync(db, player, count, 120);

        var statistics = (await db.BeatLeaderScores.FirstAsync()).Statistics;
        var plays = Enumerable.Range(1, count).Select(i => new BeatLeaderScore
        {
            PlayerId = livePlayer, BeatLeaderScoreId = BeatLeaderScoreId.TryCreate(i + count).Value,
            SongDifficultyId = new SongDifficultyId(i), SetAt = _ingestionTime.AddSeconds(i), Statistics = statistics,
            BaseScore = BaseScore.TryCreate(900).Value, Modifiers = default, BadCuts = 0, MissedNotes = 0,
            IsFullCombo = false, MaxCombo = 1
        }).ToArray();

        await MeasureAsync("live", async () =>
        {
            foreach (var play in plays)
            {
                var result = await scores.ImportAsync(play, live.PlatformAccountId, default);

                foreach (var impacted in result!.Value.ImpactedContextsWithPoints)
                {
                    await points.ExecuteAsync(livePlayer, impacted);
                    await achievements.ExecuteAsync(livePlayer, impacted.GuildId, impacted.Id);
                }
            }
        });
        await VerifyIngestionAsync(db, livePlayer, count, 122.5);

        async Task MeasureAsync(string label, Func<Task> run)
        {
            commands.Count = 0;
            var start = Stopwatch.GetTimestamp();

            await run();

            var elapsed = Stopwatch.GetElapsedTime(start);

            Console.WriteLine(
                $"Ingestion {iteration} {label}: {elapsed.TotalMilliseconds:F1} ms, {commands.Count} commands");
        }
    }

    private static async Task VerifyIngestionAsync(
        ServerDbContext db, PlayerId id, int count, double capPoints, int rank = 1)
    {
        (await db.Scores.CountAsync(x => x.PlayerId == id)).Should().Be(count);
        (await db.PointGivingRankedScores.CountAsync(x => x.PlayerId == id && x.IsSelected && x.Rank == rank))
            .Should().Be(count * 2);
        (await db.MemberAchievementStats.CountAsync(x => x.PlayerId == id && x.IsEarned))
            .Should().Be(1 + count / 2);
        (await db.ContextMembers.SingleAsync(x => x.PlayerId == id)).Xp.Should().Be(Xp.TryCreate(count * 10).Value);
        var totals = await db.MemberPointStats
            .Where(x => x.PlayerId == id)
            .ToArrayAsync();

        totals.Should().HaveCount(2);
        foreach (var total in totals)
        {
            var expected = (total.PointId == _point ? capPoints : 100) * (1 - Math.Pow(0.95, count)) / 0.05;

            total.PassCount.Should().Be(count);
            total.Points.Should().BeApproximately((float)expected, 0.01f);
        }
    }
}
