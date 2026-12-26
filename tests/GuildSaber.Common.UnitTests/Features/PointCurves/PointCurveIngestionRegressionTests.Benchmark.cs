using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Color = System.Drawing.Color;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.PointCurves;

public partial class PointCurveIngestionRegressionTests
{
    [Test]
    public async Task BenchmarkLiveScoresWithCurveRefresh()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1",
            "Set GUILDSABER_BENCHMARK=1 to measure live ingestion with curve refresh.");

        const int players = 24;
        var samples = new double[3];

        for (var run = 0; run <= samples.Length; run++)
        {
            await using var database = await PointCurveTestDatabase.CreateAsync(true);
            var db = database.Context;
            var queue = new Queue();

            await SeedCurveBenchmarkAsync(database, players);
            await using var provider = Services(database, queue, new Commands());
            await using var scope = provider.CreateAsyncScope();
            var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
            var points = scope.ServiceProvider.GetRequiredService<MemberPointStatsPipeline>();
            var achievements = scope.ServiceProvider.GetRequiredService<MemberAchievementStatsPipeline>();
            var timer = Stopwatch.StartNew();

            for (var player = 1; player <= players; player++)
            for (var map = 1; map <= 2; map++)
            {
                // After the first three players, every fourth arrival sets a new benchmark on each map.
                var id = 2 * (player - 1) + map;
                var score = new BeatLeaderScore
                {
                    PlayerId = new PlayerId(player), SongDifficultyId = new SongDifficultyId(map),
                    BeatLeaderScoreId = BeatLeaderScoreId.TryCreate(id).Value,
                    BaseScore = BaseScore.TryCreate(player % 4 == 0 ? 710 + 10 * player : 600 - player).Value,
                    SetAt = DateTimeOffset.UnixEpoch.AddMinutes(id), Modifiers = default,
                    MaxCombo = null, IsFullCombo = false, MissedNotes = 0, BadCuts = 0, Statistics = null
                };
                var result = await scores.ImportAsync(score, Account(player), CancellationToken.None)
                             ?? throw new InvalidOperationException("The player's account was not linked.");

                foreach (var context in result.ImpactedContextsWithPoints)
                {
                    await points.ExecuteAsync(score.PlayerId, context);
                    await achievements.ExecuteAsync(score.PlayerId, context.GuildId, context.Id);
                }

                await queue.DrainAsync();
            }

            timer.Stop();
            if (run > 0) samples[run - 1] = timer.Elapsed.TotalMilliseconds;

            var curves = await db.RankedMapPointCurves.ToArrayAsync();
            var totals = await db.MemberPointStats.ToArrayAsync();
            var balances = await db.ContextMembers.Select(x => x.Xp).ToArrayAsync();

            curves.Should().HaveCount(2);
            foreach (var curve in curves)
                curve.BenchmarkAccuracies.Should().Equal(0.95, 0.91, 0.87);

            (await db.PointGivingRankedScores.CountAsync(x => x.IsSelected && x.Rank > 0)).Should().Be(4 * players);
            totals.Should().HaveCount(2 * players).And.OnlyContain(x => x.PassCount == 2);
            totals.Where(x => x.PointId != _point).Should().OnlyContain(x => x.Points == 195);
            totals.Where(x => x.PointId == _point)
                .OrderByDescending(x => x.Points)
                .Take(3)
                .Select(x => x.Points)
                .Should().Equal(243.75f, 234f, 224.25f);
            (await db.MemberAchievementStats.CountAsync(x => x.IsEarned)).Should().Be(2 * players);
            balances.Should().HaveCount(players).And.OnlyContain(x => x == Xp.TryCreate(20).Value);
        }

        Console.WriteLine($"Live CPP + CAP ({2 * players} plays including curve refresh, XP and points) "
                          + $"{string.Join(", ", samples.Select(ms => $"{ms:F1} ms"))}, "
                          + $"median {samples.Order().ElementAt(1):F1} ms");
    }

    private static SteamId Account(int player) => SteamId.TryCreate(SteamId.MinValue + (uint)player).Value;

    private static async Task SeedCurveBenchmarkAsync(PointCurveTestDatabase database, int players)
    {
        var db = database.Context;

        await PointCurveTestDatabase.AddMapsAsync(db, 2);
        for (var player = 1; player <= players; player++)
        {
            var id = new PlayerId(player);
            var account = Account(player);

            if (player > 1) await database.AddPlayerAsync(player);
            await db.Players
                .Where(x => x.Id == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, account));
        }

        var context = await db.Contexts
            .AsTracking()
            .Include(x => x.Points)
            .SingleAsync();
        var cap = context.Points.Single();

        cap.WeightingSettings = WeightingSettings.Default;
        cap.CurveSettings.MapCurvePolicy = PointCurvePolicy.ScoreDerivedMapCurve;
        cap.CurveSettings.RunnerUpRewardFractions = [0.8, 0.6];
        context.Points.Add(new Point
        {
            GuildId = context.GuildId,
            Info = PointInfo.TryCreate("CPP", "Challenge Pass points").Value,
            CurveSettings = new CurveSettings
            {
                Difficulty = cap.CurveSettings.Difficulty, Accuracy = new CustomCurve([])
            },
            WeightingSettings = WeightingSettings.Default
        });
        db.AddRange(
            new DiffStarAchievement(default, context.Id, new AchievementInfo("Pass XP", Color.White),
                default, default, DifficultyStar.TryCreate(0).Value, 2) { PerPassXp = Xp.TryCreate(10).Value },
            new XpThresholdAchievement(default, context.Id, new AchievementInfo("Level 1", Color.White),
                default, default, Xp.TryCreate(20).Value));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }
}