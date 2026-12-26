using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private const int ScaleMembers = 5_000;
    private const int ScaleMaps = 10_000;

    private static int ScalePasses(int player) => 40 + 80 * ((player + 2) % 5);

    [Test]
    public async Task BenchmarkCommunityScale()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_SCALE_BENCHMARK") == "1", "Opt-in large dataset");

        await using var database = await PointCurveTestDatabase.CreateAsync(true);

        await SeedScaleAsync(database);
        await MeasureScaleRebuildAsync(database);
        await MeasureScalePointsAsync(database);
        await MeasureScaleAchievementsAsync(database);
        await MeasureScaleMapAsync(database);
        await MeasureScaleHistoryAsync(database);
        await MeasureScaleSettingsAsync(database, false);
        await MeasureScaleSettingsAsync(database, true);
        await MeasureScaleCurveBurstAsync(database);
        await MeasureScaleLiveMixAsync(database);
    }

    private static async Task SeedScaleAsync(PointCurveTestDatabase database)
    {
        var db = database.Context;
        var start = Stopwatch.GetTimestamp();
        var timeout = db.Database.GetCommandTimeout();

        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));

        for (var player = 2; player <= ScaleMembers; player++)
        {
            database.AddPlayer(player);
            if (player % 500 != 0) continue;

            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }

        await PointCurveTestDatabase.AddMapsAsync(db, ScaleMaps, ScaleMaps);
        await ConfigureBenchmarkAsync(db, ScaleMaps / BenchmarkLevels);

        // Equal cohorts have 200, 600, 1,000, 1,400 or 1,800 plays. Each member has one shared
        // map, plus distinct matches spread across the catalog and four unranked plays per match.
        for (var offset = 0; offset < ScaleMembers; offset += 100)
        {
            await db.Database.ExecuteSqlAsync($"""
                                               INSERT INTO "Scores" ("PlayerId", "SongDifficultyId", "BaseScore", "Modifiers", "SetAt",
                                                   "IsFullCombo", "MissedNotes", "BadCuts", "Type", "BeatLeaderScoreId")
                                               SELECT p, CASE WHEN k = 0 THEN 1
                                                              WHEN k % 5 = 0 THEN 2 + (p * 71 + (k / 5) * 103) % 9999
                                                              ELSE 10001 + (p * 53 + k * 37) % 10000 END,
                                                   650 + 10 * (p % 25), 0, timestamp '2026-11-01' + k * interval '1 minute',
                                                   true, 0, 0, {(int)AbstractScore.EScoreType.BeatLeader}, 100001 + p * 2000 + k
                                               FROM generate_series({offset + 1}, {offset + 100}) p
                                               CROSS JOIN LATERAL generate_series(0, 199 + 400 * ((p + 2) % 5)) k
                                               """);
            if (offset % 1000 == 900)
                Console.WriteLine($"Seeded {offset + 100} histories at {Stopwatch.GetElapsedTime(start)}");
        }

        await db.Database.ExecuteSqlRawAsync("""ANALYZE "Scores" """);

        for (var offset = 0; offset < ScaleMaps; offset += 500)
            await db.Database.ExecuteSqlAsync($"""
                                               INSERT INTO "RankedScores" ("GuildId", "ContextId", "RankedMapId", "SongDifficultyId", "PointId",
                                                   "PlayerId", "ScoreId", "IsSelected", "EffectiveScore", "EditedAt", "Type", "RawPoints", "Rank")
                                               SELECT 2, 2, s."SongDifficultyId", s."SongDifficultyId", p."Id",
                                                   s."PlayerId", s."Id", true, s."BaseScore", s."SetAt", {(int)RankedScore.ERankedScoreType.Valid},
                                                   100 + s."BaseScore" / 40.0,
                                                   dense_rank() OVER (PARTITION BY s."SongDifficultyId" ORDER BY s."BaseScore" DESC)
                                               FROM "Scores" s CROSS JOIN "Points" p
                                               WHERE s."SongDifficultyId" BETWEEN {offset + 1} AND {offset + 500}
                                               """);

        await db.Database.ExecuteSqlRawAsync("""
                                             ANALYZE "RankedScores"; ANALYZE "ContextMembers"; ANALYZE "RankedMaps";
                                             ANALYZE "Achievements"; ANALYZE "MapVersions"; ANALYZE "RankedMapCategories"
                                             """);
        db.Database.SetCommandTimeout(timeout);
        (await db.Scores.CountAsync()).Should().Be(5_000_000);
        (await db.RankedScores.CountAsync()).Should().Be(2_000_000);
        Console.WriteLine($"Seeded all scores and rankings in {Stopwatch.GetElapsedTime(start)}");
    }
}