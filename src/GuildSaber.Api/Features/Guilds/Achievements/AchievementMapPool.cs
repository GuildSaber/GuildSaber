using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.RankedMaps;

namespace GuildSaber.Api.Features.Guilds.Achievements;

internal static class AchievementMapPool
{
    public static Expression<Func<PassAchievement, RankedMap, bool>> MatchesCategory => (achievement, map) =>
        achievement.CategoryMatch == MapPoolCategoryMatch.AllMaps
        || achievement.CategoryMatch == MapPoolCategoryMatch.Uncategorized && !map.Categories.Any()
        || achievement.CategoryMatch == MapPoolCategoryMatch.AnyTagged && map.Categories.Any()
        || achievement.CategoryMatch == MapPoolCategoryMatch.AnySelected
        && achievement.PoolCategories.Any(category => map.Categories.Any(tag => tag.Id == category.Id))
        || achievement.CategoryMatch == MapPoolCategoryMatch.AllSelected
        && achievement.PoolCategories.Any()
        && achievement.PoolCategories.All(category => map.Categories.Any(tag => tag.Id == category.Id));

    public static Expression<Func<PassAchievement, RankedMap, bool>> Matches => (achievement, map) =>
        MatchesCategory.Invoke(achievement, map)
        && (achievement is RankedMapListAchievement
            && map.Achievements.Any(candidate => candidate.Id == achievement.Id)
            || achievement is DiffStarAchievement
            && map.Rating.DiffStar >= ((DiffStarAchievement)achievement).MinStar
            && (((DiffStarAchievement)achievement).MaxStar == null
                || map.Rating.DiffStar < ((DiffStarAchievement)achievement).MaxStar!.Value)
            || achievement is AccStarAchievement
            && map.Rating.AccStar >= ((AccStarAchievement)achievement).MinStar
            && (((AccStarAchievement)achievement).MaxStar == null
                || map.Rating.AccStar < ((AccStarAchievement)achievement).MaxStar!.Value));

    public static Expression<Func<PassAchievement, Category, bool>> RewardsCategory => (achievement, category) =>
        achievement.CategoryMatch == MapPoolCategoryMatch.AllMaps
        || achievement.CategoryMatch == MapPoolCategoryMatch.AnyTagged
        || achievement.PoolCategories.Any(candidate => candidate.Id == category.Id);
}