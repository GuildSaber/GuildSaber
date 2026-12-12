using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapResponses;

namespace GuildSaber.CSharpClient.Routes.RankedMaps;

public static class RankedMapXpExtensions
{
    /// <summary>Returns the estimated first-pass gain, or null if the balance would not increase.</summary>
    /// <param name="map">A ranked map with the player's scores.</param>
    /// <param name="categoryId">The category balance to preview, or null for context XP.</param>
    public static Xp? GetEstimatedPassXp(this RankedMapWithScores map, CategoryId? categoryId)
    {
        if (categoryId is not { } category || map.EstimatedPassXp is null)
            return map.EstimatedPassXp;

        if (map.EstimatedPassXpByCategory is { } estimates)
        {
            foreach (var estimate in estimates)
                if (estimate.CategoryId == category)
                    return estimate.Amount;

            return null;
        }

        // Older servers only provide the context total and the listed achievements.
        if (!map.RankedMap.CategoryIds.Contains(category)) return null;

        double gain = 0;
        foreach (var achievement in map.RankedMap.Achievements)
            if (achievement.Requirement is Requirement.Pass { PerPassXp: { } reward } pass
                && pass.CategoryFilter switch
                {
                    null or CategoryFilter.AllMaps or CategoryFilter.AnyTagged => true,
                    CategoryFilter.AnySelected any => any.CategoryIds.Contains(category),
                    CategoryFilter.AllSelected all => all.CategoryIds.Contains(category),
                    _ => false
                })
                gain += reward;

        return gain > 0 ? Xp.CreateUnsafe((float)Math.Min(gain, Xp.MaxValue)) : null;
    }
}