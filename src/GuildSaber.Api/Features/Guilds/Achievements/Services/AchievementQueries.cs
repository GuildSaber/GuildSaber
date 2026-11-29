using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Achievements.Services;

public sealed class AchievementQueries(ServerDbContext dbContext)
{
    internal async Task<AchievementResponses.AchievementView[]> ReadVisibleAsync(
        IQueryable<Achievement> query, PlayerId? viewer, CancellationToken token)
    {
        var achievements = await query
            .Where(AchievementMappers.VisibleTo(dbContext, viewer))
            .OrderBy(x => x.Id)
            .AsSplitQuery()
            .Select(x => x.MapEdit())
            .ToArrayAsync(token);

        var visibleNames = await ReadVisibleNamesAsync(achievements
            .SelectMany(x => x.PrerequisiteGroups)
            .SelectMany(x => x.AchievementIds), viewer, token);
        return achievements.Select(achievement => achievement.ToPublic(visibleNames)).ToArray();
    }

    internal async Task<Dictionary<AchievementId, string>> ReadVisibleNamesAsync(
        IEnumerable<AchievementId> achievementIds, PlayerId? viewer, CancellationToken token)
        => achievementIds.Distinct().ToArray() switch
        {
            [] => [],
            var ids => await dbContext.Achievements
                .Where(x => ((IEnumerable<AchievementId>)ids).Contains(x.Id))
                .Where(AchievementMappers.VisibleTo(dbContext, viewer))
                .Select(x => new { x.Id, x.Info.Name })
                .ToDictionaryAsync(x => x.Id, x => x.Name, token)
        };
}