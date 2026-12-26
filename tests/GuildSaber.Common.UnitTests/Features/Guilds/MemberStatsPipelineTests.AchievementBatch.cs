using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Color = System.Drawing.Color;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task AchievementRefresh_ShouldKeepDifferentMapPoolsAndBalancesSeparateForEachMember()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;

        await database.AddPlayerAsync(2);
        await database.AddPlayerAsync(3);
        await PointCurveTestDatabase.AddMapsAsync(db, 2);

        var context = await db.Contexts.SingleAsync();
        var maps = await db.RankedMaps.AsTracking().Include(x => x.Categories).OrderBy(x => x.Id).ToArrayAsync();
        var tech = new Category
        {
            GuildId = context.GuildId, ContextId = context.Id, Info = CategoryInfo.TryCreate("Tech", "Tech").Value
        };
        var speed = new Category
        {
            GuildId = context.GuildId, ContextId = context.Id, Info = CategoryInfo.TryCreate("Speed", "Speed").Value
        };

        maps[0].Categories.Add(tech);
        maps[0].Categories.Add(speed);
        await db.SaveChangesAsync();

        var pool = new AccStarAchievement(default, context.Id, new AchievementInfo("Tech passes", Color.White),
            default, default, AccuracyStar.CreateUnsafe(5), 2, AccuracyStar.CreateUnsafe(6))
        {
            CategoryMatch = MapPoolCategoryMatch.AnySelected, PoolCategories = [tech], PerPassXp = Xp.TryCreate(3).Value
        };
        var list = new RankedMapListAchievement(default, context.Id, new AchievementInfo("Untagged", Color.White),
            default, default, 1)
        {
            RankedMaps = maps, CategoryMatch = MapPoolCategoryMatch.Uncategorized, PerPassXp = Xp.TryCreate(4).Value
        };
        var bonus = new XpThresholdAchievement(default, context.Id, new AchievementInfo("Transfer", Color.White),
            default, Xp.TryCreate(7).Value, Xp.TryCreate(3).Value)
        {
            RequiredXpCategoryId = tech.Id, CompletionXpCategoryId = speed.Id
        };
        var threshold = new XpThresholdAchievement(default, context.Id, new AchievementInfo("Speed", Color.White),
            default, default, Xp.TryCreate(7).Value) { RequiredXpCategoryId = speed.Id };

        db.Achievements.AddRange(pool, list, bonus, threshold);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var members = scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>();
        var players = db.ContextMembers.Select(x => x.PlayerId);

        await AddPassAsync(1, 1, 1);
        await AddPassAsync(2, 1, 2);
        await AddPassAsync(3, 2, 2);
        await members.ExecuteAsync(context, players, refreshPoints: false);

        await VerifyAsync(1, 14, 3, 7, pool.Id, list.Id, bonus.Id, threshold.Id);
        await VerifyAsync(2, 4, 0, 0, list.Id);
        await VerifyAsync(3, 0, 0, 0);

        await db.Scores.Where(x => x.PlayerId == new PlayerId(1)).ExecuteDeleteAsync();
        await AddPassAsync(4, 3, 1);
        await members.ExecuteAsync(context, players, refreshPoints: false);

        await VerifyAsync(1, 0, 0, 0);
        await VerifyAsync(2, 4, 0, 0, list.Id);
        await VerifyAsync(3, 10, 3, 7, pool.Id, bonus.Id, threshold.Id);
        return;

        async Task AddPassAsync(int id, int player, int map)
        {
            var play = await database.AddScoreAsync(id, 800, playerId: player);

            await db.Scores.Where(x => x.Id == play.Id).ExecuteUpdateAsync(update =>
                update.SetProperty(x => x.SongDifficultyId, new SongDifficultyId(map)));
            await scores.RecalculatePlayerScoresForMapAsync(new RankedMapId(map), _point, new PlayerId(player));
        }

        async Task VerifyAsync(int id, int total, int techXp, int speedXp, params AchievementId[] progress)
        {
            var player = new PlayerId(id);
            var member = await db.ContextMembers
                .Include(x => x.CategoryXp)
                .Include(x => x.AchievementStats)
                .AsSplitQuery()
                .SingleAsync(x => x.PlayerId == player);

            member.Xp.Should().Be(Xp.TryCreate(total).Value);
            member.CategoryXp.Single(x => x.CategoryId == tech.Id).Xp.Should().Be(Xp.TryCreate(techXp).Value);
            member.CategoryXp.Single(x => x.CategoryId == speed.Id).Xp.Should().Be(Xp.TryCreate(speedXp).Value);
            member.AchievementStats.Select(x => x.AchievementId).Should().BeEquivalentTo(progress);
            foreach (var stat in member.AchievementStats)
            {
                stat.IsEarned.Should().Be(stat.AchievementId != pool.Id);
                stat.PassCount.Should().Be(stat.AchievementId == pool.Id || stat.AchievementId == list.Id ? 1 : null);
            }
        }
    }
}