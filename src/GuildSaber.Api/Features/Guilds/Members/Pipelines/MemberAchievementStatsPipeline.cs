using System.Data;
using System.Runtime.CompilerServices;
using GuildSaber.Api.Features.Guilds.Achievements;
using GuildSaber.Api.Features.RankedScores;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Members.Pipelines;

public sealed class MemberAchievementStatsPipeline(
    ServerDbContext dbContext,
    ILogger<MemberAchievementStatsPipeline> logger)
{
    private const string LockMemberSql = $$"""
                                           SELECT 1 FROM "{{nameof(ServerDbContext.ContextMembers)}}"
                                           WHERE "{{nameof(ContextMember.GuildId)}}" = {0}
                                             AND "{{nameof(ContextMember.ContextId)}}" = {1}
                                             AND "{{nameof(ContextMember.PlayerId)}}" = {2}
                                           FOR UPDATE
                                           """;

    private sealed record ProgressionRule(
        AchievementId Id,
        Xp CompletionXp,
        CategoryId? CompletionXpCategoryId,
        PrerequisiteGroup[] PrerequisiteGroups,
        Xp? PerPassXp,
        Xp? RequiredXp,
        CategoryId? RequiredXpCategoryId,
        uint? RequiredPassCount,
        int PassCount);

    private sealed record PrerequisiteGroup(int RequiredCount, AchievementId[] AchievementIds);

    public Task ExecuteAsync(
        PlayerId playerId, GuildId guildId, ContextId contextId, CancellationToken token = default)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (pipeline: this, playerId, guildId, contextId),
            static (state, token) => state.pipeline.RecalculateAsync(
                state.playerId, state.guildId, state.contextId, token), token);

    private async Task RecalculateAsync(PlayerId playerId, GuildId guildId, ContextId contextId,
                                        CancellationToken token)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Recalculating progression for player {PlayerId} in context {ContextId}", playerId,
                contextId);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        dbContext.ChangeTracker.Clear();
        await dbContext.Database.ExecuteSqlAsync(
            FormattableStringFactory.Create(LockMemberSql, guildId.Value, contextId.Value, playerId.Value), token);

        var member = await dbContext.ContextMembers
            .AsTracking()
            .Include(x => x.CategoryXp)
            .SingleOrDefaultAsync(x => x.GuildId == guildId && x.ContextId == contextId && x.PlayerId == playerId,
                token);
        if (member is null)
            return;

        // Several scores or point types can qualify the same map. Read its ID once across all achievement pools.
        var passedMapIds = await dbContext.RankedScores
            .Where(RankedScoreExtensions.IsValidPassesExpression)
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId)
            .Select(x => x.RankedMapId)
            .Distinct()
            .ToArrayAsync(token);
        var passedMaps = dbContext.RankedMaps
            .Where(map => map.ContextId == contextId && ((IEnumerable<RankedMapId>)passedMapIds).Contains(map.Id));
        var contextAchievements = dbContext.Achievements.Where(x => x.ContextId == contextId);

        var matchedPasses =
            from achievement in contextAchievements.OfType<PassAchievement>()
            from map in passedMaps.Where(map => AchievementMapPool.Matches.Invoke(achievement, map))
            select new { Achievement = achievement, Map = map };
        var passCounts = matchedPasses
            .GroupBy(pass => pass.Achievement.Id)
            .Select(passes => new { AchievementId = passes.Key, Count = (int?)passes.Count() });

        // Prerequisites are nested within their groups, with no sibling collections to multiply the rows.
        var achievements = await contextAchievements
            .LeftJoin(passCounts, achievement => achievement.Id, count => count.AchievementId,
                (achievement, count) => new { Achievement = achievement, PassCount = count!.Count ?? 0 })
            .OrderBy(x => x.Achievement.Id)
            .Select(x => new ProgressionRule(
                x.Achievement.Id, x.Achievement.CompletionXp, x.Achievement.CompletionXpCategoryId,
                x.Achievement.PrerequisiteGroups
                    .Select(g => new PrerequisiteGroup(g.RequiredCount, g.Prerequisites
                        .Select(prerequisite => prerequisite.RequiredAchievementId)
                        .ToArray()))
                    .ToArray(),
                x.Achievement is PassAchievement ? ((PassAchievement)x.Achievement).PerPassXp : null,
                x.Achievement is XpThresholdAchievement ? ((XpThresholdAchievement)x.Achievement).RequiredXp : null,
                x.Achievement is XpThresholdAchievement
                    ? ((XpThresholdAchievement)x.Achievement).RequiredXpCategoryId
                    : null,
                x.Achievement is PassAchievement ? ((PassAchievement)x.Achievement).RequiredPassCount : null,
                x.PassCount))
            .AsSingleQuery()
            .ToArrayAsync(token);

        var stats = await dbContext.MemberAchievementStats.AsTracking()
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId)
            .ToDictionaryAsync(x => x.AchievementId, token);

        var rewardedCategories =
            achievements.Any(achievement => achievement is { PerPassXp: not null, PassCount: > 0 })
                ? await (
                        from pass in matchedPasses
                        where pass.Achievement.PerPassXp != null
                        from category in pass.Map.Categories.Where(category =>
                            AchievementMapPool.RewardsCategory.Invoke(pass.Achievement, category))
                        group category by new { AchievementId = pass.Achievement.Id, CategoryId = category.Id }
                        into passes
                        select new { passes.Key.AchievementId, passes.Key.CategoryId, PassCount = passes.Count() })
                    .ToArrayAsync(token)
                : [];
        var categoriesByAchievement = rewardedCategories.ToLookup(reward => reward.AchievementId);

        var categoryXp = new Dictionary<CategoryId, double>();
        var earned = new HashSet<AchievementId>();
        double contextXp = 0;
        var hasXp = achievements.Any(achievement =>
            achievement.PerPassXp.HasValue || achievement.CompletionXp > default(Xp) ||
            achievement.RequiredXp.HasValue);

        foreach (var achievement in achievements)
        {
            if (achievement.RequiredXpCategoryId is { } categoryId)
                categoryXp.TryAdd(categoryId, 0);

            if (achievement.PerPassXp is not { } perPassXp) continue;

            var amount = (double)(float)perPassXp;
            contextXp += amount * achievement.PassCount;
            foreach (var reward in categoriesByAchievement[achievement.Id])
                categoryXp[reward.CategoryId] =
                    categoryXp.GetValueOrDefault(reward.CategoryId) + amount * reward.PassCount;
        }

        // Start from pass rewards. A completion bonus can unlock further achievements, and each contributes once.
        bool changed;
        do
        {
            token.ThrowIfCancellationRequested();
            changed = false;
            foreach (var achievement in achievements)
            {
                if (earned.Contains(achievement.Id) || !MeetsRequirement(achievement)
                                                    || !achievement.PrerequisiteGroups.All(group =>
                                                        group.AchievementIds.Count(earned.Contains) >=
                                                        group.RequiredCount))
                    continue;

                earned.Add(achievement.Id);
                if (achievement.CompletionXp > default(Xp))
                {
                    contextXp += (float)achievement.CompletionXp;
                    if (achievement.CompletionXpCategoryId is { } category)
                        categoryXp[category] = categoryXp.GetValueOrDefault(category) + (float)achievement.CompletionXp;
                }

                changed = true;
            }
        } while (changed);

        foreach (var achievement in achievements)
        {
            var isEarned = earned.Contains(achievement.Id);
            stats.TryGetValue(achievement.Id, out var stat);
            if (!isEarned && achievement.PassCount == 0)
            {
                if (stat is not null)
                    dbContext.MemberAchievementStats.Remove(stat);

                continue;
            }

            if (stat is null)
            {
                stat = new MemberAchievementStat
                {
                    GuildId = guildId, ContextId = contextId, PlayerId = playerId, AchievementId = achievement.Id
                };
                dbContext.MemberAchievementStats.Add(stat);
            }

            stat.PassCount = achievement.PassCount > 0 ? achievement.PassCount : null;
            stat.IsEarned = isEarned;
        }

        member.Xp = hasXp ? ToXp(contextXp) : null;
        var existingBalances = member.CategoryXp.ToDictionary(balance => balance.CategoryId);
        foreach (var balance in existingBalances.Values)
            if (!categoryXp.ContainsKey(balance.CategoryId))
                dbContext.MemberCategoryXp.Remove(balance);

        foreach (var (categoryId, total) in categoryXp)
            if (existingBalances.TryGetValue(categoryId, out var balance))
                balance.Xp = ToXp(total);
            else
                dbContext.MemberCategoryXp.Add(new MemberCategoryXp
                {
                    GuildId = guildId, ContextId = contextId, PlayerId = playerId, CategoryId = categoryId,
                    Xp = ToXp(total)
                });

        if (dbContext.ChangeTracker.HasChanges())
        {
            // Give waiting refreshes a new row version to retry against, even when only child stats changed.
            dbContext.Entry(member).Property(x => x.Xp).IsModified = true;
            await dbContext.SaveChangesAsync(token);
        }

        await transaction.CommitAsync(token);
        return;

        bool MeetsRequirement(ProgressionRule achievement) => achievement switch
        {
            { RequiredXp: { } xp } => ToXp(achievement.RequiredXpCategoryId is { } category
                ? categoryXp.GetValueOrDefault(category)
                : contextXp) >= xp,
            { RequiredPassCount: { } count } => achievement.PassCount >= count,
            _ => true
        };
    }

    private static Xp ToXp(double amount) => Xp.CreateUnsafe((float)Math.Min(amount, Xp.MaxValue)).Value;
}