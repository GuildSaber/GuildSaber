using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static int ScaleMapId(int player, int pass)
        => pass == 0 ? 1 : 2 + (player * 71 + pass * 103) % (ScaleMaps - 1);

    private static async Task MeasureScaleAchievementsAsync(PointCurveTestDatabase database)
    {
        var commands = new CommandCounter();
        await using var provider = Services(database, commands);
        var db = database.Context;
        var contextId = await db.Contexts.Select(x => x.Id).SingleAsync();

        await MeasureAsync("Scale achievement rename", false, "First pool");
        await MeasureAsync("Scale achievement restore name", false);
        await MeasureAsync("Scale achievement per-pass XP", true, perPassXp: 2);
        await MeasureAsync("Scale achievement restore per-pass XP", true);
        await MeasureAsync("Scale achievement required passes", true, requiredPasses: 16);
        await MeasureAsync("Scale achievement restore required passes", true);

        Task MeasureAsync(
            string label, bool refresh, string name = "Pool 1", float perPassXp = 2.5f, uint requiredPasses = 8)
            => MeasureAchievementEditAsync(db, provider, commands, contextId, label, refresh,
                (name, Xp.TryCreate(perPassXp).Value, requiredPasses),
                () => VerifyScaleAchievementsAsync(db, perPassXp, requiredPasses));
    }

    // The seed repeats the first four maps' categories in map ID order.
    private static Task<CategoryId[]> LoadScaleCategoriesAsync(ServerDbContext db)
        => (from map in db.RankedMaps
            from category in map.Categories
            where map.Id <= new RankedMapId(4)
            orderby map.Id
            select category.Id).ToArrayAsync();

    private static async Task VerifyScaleAchievementsAsync(
        ServerDbContext db, float perPassXp = 2.5f, uint requiredPasses = 8, int? excludedMap = null)
    {
        var categories = await LoadScaleCategoriesAsync(db);
        var members = await db.ContextMembers.ToDictionaryAsync(x => x.PlayerId, x => x.Xp);
        var balances = await db.MemberCategoryXp.ToDictionaryAsync(x => (x.PlayerId, x.CategoryId), x => x.Xp);
        var stats = await db.MemberAchievementStats.ToDictionaryAsync(
            x => (x.PlayerId, x.AchievementId), x => (x.IsEarned, x.PassCount));

        categories.Should().HaveCount(4).And.OnlyHaveUniqueItems();
        members.Should().HaveCount(ScaleMembers);
        balances.Should().HaveCount(ScaleMembers * 4);
        for (var id = 1; id <= ScaleMembers; id++)
        {
            var player = new PlayerId(id);
            var passes = new int[BenchmarkLevels];
            var categoryXp = new float[4];
            var count = ScalePasses(id);

            // Count each seeded map once, independent of the number of point systems or attempts.
            for (var k = 0; k < count; k++)
            {
                var mapId = ScaleMapId(id, k);

                if (mapId == excludedMap) continue;

                var pool = (mapId - 1) / (ScaleMaps / BenchmarkLevels);

                passes[pool]++;
                categoryXp[(mapId - 1) % 4] += pool == 0 ? perPassXp : 2.5f;
            }

            var xp = categoryXp.Sum();
            var earned = new bool[BenchmarkLevels];

            for (var i = 0; i < BenchmarkLevels; i++)
            {
                earned[i] = passes[i] >= (i == 0 ? requiredPasses : 8u);
                if (earned[i]) xp += 5;
                if (passes[i] > 0) CheckStat(i + 1, earned[i], passes[i]);
            }

            // Only earned checkpoints have a row, and they require their own pool as well as total XP.
            for (var level = 1; level <= BenchmarkLevels; level++)
                if (earned[level - 1] && xp >= 25 * level)
                    CheckStat(BenchmarkLevels + level, true, null);

            members[player].Should().Be(Xp.TryCreate(xp).Value);
            for (var i = 0; i < categories.Length; i++)
                balances[(player, categories[i])].Should().Be(Xp.TryCreate(categoryXp[i]).Value);

            void CheckStat(int achievement, bool isEarned, int? passCount)
            {
                if (!stats.Remove((player, new AchievementId(achievement)), out var stat)
                    || stat != (isEarned, passCount))
                    throw new InvalidOperationException(
                        $"Unexpected progress for player {id}, achievement {achievement}.");
            }
        }

        stats.Should().BeEmpty();
    }
}