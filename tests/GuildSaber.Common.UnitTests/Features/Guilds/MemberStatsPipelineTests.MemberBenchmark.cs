using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Color = System.Drawing.Color;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private const int BenchmarkMembers = 160;
    private const int BenchmarkLevels = 16;
    private const int MapsPerLevel = 8;

    [Test]
    public async Task BenchmarkMemberStats()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1",
            "Set GUILDSABER_BENCHMARK=1 to benchmark member stats.");

        await using var database = await PointCurveTestDatabase.CreateAsync(true);

        await SeedMemberBenchmarkAsync(database);
        var commands = new CommandCounter();
        await using var provider = Services(database, commands);
        var db = database.Context;
        var context = await db.Contexts.Include(x => x.Points).SingleAsync();

        for (var run = 0; run <= 3; run++)
        {
            // Include writes on every run. Setup, reset and verification are outside the timed region.
            await db.MemberPointStats.ExecuteDeleteAsync();
            await db.MemberAchievementStats.ExecuteDeleteAsync();
            await db.MemberCategoryXp.ExecuteDeleteAsync();
            await db.ContextMembers.ExecuteUpdateAsync(update => update.SetProperty(x => x.Xp, (Xp?)null));

            await using var scope = provider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var pipeline = services.GetRequiredService<MemberStatsPipeline>();
            var players = services.GetRequiredService<ServerDbContext>().ContextMembers.Select(x => x.PlayerId);

            commands.Count = 0;
            var start = Stopwatch.GetTimestamp();

            await pipeline.ExecuteAsync(context, players);
            var elapsed = Stopwatch.GetElapsedTime(start);

            Console.WriteLine(
                $"Member refresh {run} ({BenchmarkMembers} players, {MapsPerLevel * BenchmarkLevels} maps, "
                + $"2 points, 4 categories, {BenchmarkLevels * 2} achievements) "
                + $"{elapsed.TotalMilliseconds:F1} ms, {commands.Count} commands");
            await VerifyMemberBenchmarkAsync(db);
        }
    }

    private static async Task SeedMemberBenchmarkAsync(PointCurveTestDatabase database)
    {
        var db = database.Context;

        for (var player = 2; player <= BenchmarkMembers; player++)
            await database.AddPlayerAsync(player);

        await PointCurveTestDatabase.AddMapsAsync(db, MapsPerLevel * BenchmarkLevels);

        await ConfigureBenchmarkAsync(db, MapsPerLevel);
        var context = await db.Contexts.SingleAsync();

        // Each player has passed 1 to 16 complete levels. Each play qualifies for both point systems.
        await db.Database.ExecuteSqlAsync($"""
                                           INSERT INTO "Scores" ("PlayerId", "SongDifficultyId", "BaseScore", "Modifiers", "SetAt",
                                               "IsFullCombo", "MissedNotes", "BadCuts", "Type", "BeatLeaderScoreId")
                                           SELECT p."Id", m."Id", 800, 0, '2026-11-01', true, 0, 0, {(int)AbstractScore.EScoreType.BeatLeader},
                                               (p."Id" - 1) * {MapsPerLevel * BenchmarkLevels} + m."Id"
                                           FROM "Players" p CROSS JOIN "RankedMaps" m
                                           WHERE m."Rating_DiffStar" <= 1 + (p."Id" - 1) % {BenchmarkLevels};

                                           INSERT INTO "RankedScores" ("GuildId", "ContextId", "RankedMapId", "SongDifficultyId", "PointId",
                                               "PlayerId", "ScoreId", "IsSelected", "EffectiveScore", "EditedAt", "Type", "RawPoints", "Rank")
                                           SELECT {context.GuildId.Value}, {context.Id.Value}, s."SongDifficultyId", s."SongDifficultyId", p."Id",
                                               s."PlayerId", s."Id", true, 800, s."SetAt", {(int)RankedScore.ERankedScoreType.Valid}, 120, 1
                                           FROM "Scores" s CROSS JOIN "Points" p;

                                           ANALYZE "RankedScores";
                                           ANALYZE "RankedMaps";
                                           ANALYZE "Achievements";
                                           ANALYZE "RankedMapCategories";
                                           """);
    }

    private static async Task ConfigureBenchmarkAsync(ServerDbContext db, int poolSize)
    {
        var context = await db.Contexts.AsTracking().Include(x => x.Points).SingleAsync();
        var weighted = new Point
        {
            GuildId = context.GuildId,
            Info = PointInfo.TryCreate("WGT", "Weighted points").Value,
            CurveSettings = context.Points.Single().CurveSettings,
            WeightingSettings = WeightingSettings.Default
        };
        var categories = new[] { "Speed", "Tech", "Streams", "Jumps" }.Select(name => new Category
        {
            GuildId = context.GuildId, ContextId = context.Id, Info = CategoryInfo.TryCreate(name, name).Value
        }).ToArray();
        var maps = await db.RankedMaps.AsTracking().Include(x => x.Categories).OrderBy(x => x.Id).ToArrayAsync();

        context.Points.Add(weighted);
        db.Categories.AddRange(categories);
        for (var i = 0; i < maps.Length; i++)
        {
            maps[i].Rating.DiffStar = DifficultyStar.TryCreate(1 + i / poolSize).Value;
            maps[i].Categories.Add(categories[i % categories.Length]);
        }

        // Each star range gives 8 * 2.5 pass XP plus 5 completion XP, unlocking its own XP checkpoint.
        for (var level = 1; level <= BenchmarkLevels; level++)
        {
            var pool = new AchievementId(level);

            db.Achievements.Add(new DiffStarAchievement(pool, context.Id,
                new AchievementInfo($"Pool {level}", Color.White), default, Xp.TryCreate(5).Value,
                DifficultyStar.TryCreate(level).Value, MapsPerLevel,
                DifficultyStar.TryCreate(level + 1).Value) { PerPassXp = Xp.TryCreate(2.5f).Value });
            db.Achievements.Add(new XpThresholdAchievement(new AchievementId(BenchmarkLevels + level), context.Id,
                new AchievementInfo($"Level {level}", Color.White), default, default, Xp.TryCreate(25 * level).Value)
            {
                PrerequisiteGroups =
                [
                    new AchievementPrerequisiteGroup
                    {
                        RequiredCount = 1,
                        Prerequisites = [new AchievementPrerequisite { RequiredAchievementId = pool }]
                    }
                ]
            });
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static async Task VerifyMemberBenchmarkAsync(ServerDbContext db)
    {
        var members = await db.ContextMembers.ToArrayAsync();
        var points = (await db.MemberPointStats.ToArrayAsync()).ToLookup(x => x.PlayerId);
        var balances = (await db.MemberCategoryXp.ToArrayAsync()).ToLookup(x => x.PlayerId);
        var stats = (await db.MemberAchievementStats.ToArrayAsync()).ToLookup(x => x.PlayerId);
        var multiplier = WeightingSettings.Default.Multiplier;

        members.Should().HaveCount(BenchmarkMembers);
        foreach (var member in members)
        {
            var player = member.PlayerId;
            var levels = 1 + (player.Value - 1) % BenchmarkLevels;

            member.Xp.Should().Be(Xp.TryCreate(levels * 25).Value);
            balances[player].Should().HaveCount(4).And.OnlyContain(x => x.Xp == Xp.TryCreate(levels * 5).Value);
            stats[player].Should().HaveCount(levels * 2).And.OnlyContain(x => x.IsEarned);
            stats[player].Count(x => x.PassCount == MapsPerLevel).Should().Be(levels);
            points[player].Should().HaveCount(10);
            foreach (var stat in points[player])
            {
                var passes = levels * MapsPerLevel / (stat.CategoryId is null ? 1 : 4);
                var expected = stat.PointId == _point
                    ? 120 * passes
                    : 120 * (1 - Math.Pow(multiplier, passes)) / (1 - multiplier);

                stat.PassCount.Should().Be(passes);
                stat.Points.Should().BeApproximately((float)expected, 0.001f);
            }
        }
    }
}