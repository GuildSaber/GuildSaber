using System.Linq.Expressions;
using GuildSaber.Api.Features.Guilds.Achievements;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;

internal static class AchievementStatMappers
{
    internal sealed record CheckpointDefinition(
        AchievementId Id,
        string Name,
        int Color,
        uint? RequiredPassCount,
        int TotalMapCount,
        Xp? RequiredXp,
        CategoryId? RequiredXpCategoryId,
        AchievementResponses.AchievementEditPrerequisiteGroup[] PrerequisiteGroups);

    internal static Expression<Func<ContextMember, DiscordAchievementProgress>> MapDiscordProgressExpression(
        ServerDbContext dbContext)
    {
        Expression<Func<ContextMember, AchievementId, bool>> hasEarned =
            (member, id) => member.AchievementStats.Any(stat => stat.AchievementId == id && stat.IsEarned);
        return member => new DiscordAchievementProgress(
            MainCheckpointId: dbContext.AchievementLineCheckpoints.Where(checkpoint =>
                    checkpoint.ContextId == member.ContextId &&
                    member.Context.MainAchievementLine != null &&
                    checkpoint.LineId == member.Context.MainAchievementLine.LineId &&
                    // LINQKit expands the earned predicate before EF translates it.
                    // ReSharper disable once EntityFramework.UnsupportedServerSideFunctionCall
                    hasEarned.Invoke(member, checkpoint.AchievementId))
                .OrderByDescending(checkpoint => checkpoint.Position)
                .Select(checkpoint => (AchievementId?)checkpoint.AchievementId)
                .FirstOrDefault(),
            Achievements: member.Context.Achievements.Where(achievement =>
                    achievement.DiscordBindings.RoleId != null || hasEarned.Invoke(member, achievement.Id))
                .Select(achievement => new DiscordAchievementState(
                    achievement.Id, achievement.DiscordBindings.RoleId, hasEarned.Invoke(member, achievement.Id)))
                .ToArray());
    }

    internal static Expression<Func<Achievement, CheckpointDefinition>> MapCheckpointExpression(
        ServerDbContext dbContext)
        => achievement => new CheckpointDefinition(
            Id: achievement.Id,
            Name: achievement.Info.Name,
            Color: achievement.Info.Color.ToArgb(),
            RequiredPassCount: achievement is PassAchievement ? ((PassAchievement)achievement).RequiredPassCount : null,
            TotalMapCount: achievement is PassAchievement
                ? MapCountExpression(dbContext).Invoke((PassAchievement)achievement)
                : 0,
            RequiredXp: achievement is XpThresholdAchievement ? ((XpThresholdAchievement)achievement).RequiredXp : null,
            RequiredXpCategoryId: achievement is XpThresholdAchievement
                ? ((XpThresholdAchievement)achievement).RequiredXpCategoryId
                : null,
            PrerequisiteGroups: AchievementMappers.MapPrerequisiteGroupsExpression.Invoke(achievement));

    internal static RequirementProgress MapRequirement(
        this CheckpointDefinition checkpoint, int passCount, Xp? contextXp,
        IReadOnlyDictionary<CategoryId, Xp> categoryXp)
        => checkpoint switch
        {
            { RequiredPassCount: { } required } => new RequirementProgress.Pass(passCount, required,
                checkpoint.TotalMapCount),
            { RequiredXp: { } required } => new RequirementProgress.XpThreshold(
                checkpoint.RequiredXpCategoryId is { } category
                    ? categoryXp.GetValueOrDefault(category)
                    : contextXp ?? default,
                required, checkpoint.RequiredXpCategoryId),
            _ => new RequirementProgress.Milestone()
        };

    internal static Expression<Func<PassAchievement, int>> MapCountExpression(ServerDbContext dbContext)
        => achievement => dbContext.RankedMaps.Count(map =>
            // LINQKit expands the pool predicate before EF translates the count.
            // ReSharper disable once EntityFramework.UnsupportedServerSideFunctionCall
            map.ContextId == achievement.ContextId && AchievementMapPool.Matches.Invoke(achievement, map));
}
