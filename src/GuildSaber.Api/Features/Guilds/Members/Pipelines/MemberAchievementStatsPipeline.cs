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
    // Refresh only this page's progress. The two sets of deletes are disjoint from the upserts.
    // Always advance the member version. A concurrent batch can have an older snapshot even if
    // this refresh finds unchanged totals, for example when a pass disappears and is restored.
    private const string SaveProgressionSql = $$"""
                                                WITH stats AS (
                                                    SELECT * FROM unnest({4}, {5}, {6}, {7}) AS rows(player_id, achievement_id, pass_count, is_earned)
                                                ), balances AS (
                                                    SELECT * FROM unnest({8}, {9}, {10}) AS rows(player_id, category_id, xp)
                                                ), updated_stats AS (
                                                    MERGE INTO "{{nameof(ServerDbContext.MemberAchievementStats)}}" s USING stats i
                                                    ON s."{{nameof(MemberAchievementStat.GuildId)}}" = {0} AND s."{{nameof(MemberAchievementStat.ContextId)}}" = {1}
                                                        AND s."{{nameof(MemberAchievementStat.PlayerId)}}" = i.player_id
                                                        AND s."{{nameof(MemberAchievementStat.AchievementId)}}" = i.achievement_id
                                                    WHEN MATCHED AND (s."{{nameof(MemberAchievementStat.PassCount)}}", s."{{nameof(MemberAchievementStat.IsEarned)}}")
                                                        IS DISTINCT FROM (i.pass_count, i.is_earned)
                                                        THEN UPDATE SET "{{nameof(MemberAchievementStat.PassCount)}}" = i.pass_count,
                                                                        "{{nameof(MemberAchievementStat.IsEarned)}}" = i.is_earned
                                                    WHEN NOT MATCHED THEN INSERT (
                                                        "{{nameof(MemberAchievementStat.GuildId)}}", "{{nameof(MemberAchievementStat.ContextId)}}",
                                                        "{{nameof(MemberAchievementStat.PlayerId)}}", "{{nameof(MemberAchievementStat.AchievementId)}}",
                                                        "{{nameof(MemberAchievementStat.PassCount)}}", "{{nameof(MemberAchievementStat.IsEarned)}}")
                                                        VALUES ({0}, {1}, i.player_id, i.achievement_id, i.pass_count, i.is_earned)
                                                ), removed_stats AS (
                                                    DELETE FROM "{{nameof(ServerDbContext.MemberAchievementStats)}}" s
                                                    WHERE s."{{nameof(MemberAchievementStat.GuildId)}}" = {0} AND s."{{nameof(MemberAchievementStat.ContextId)}}" = {1}
                                                        AND s."{{nameof(MemberAchievementStat.PlayerId)}}" = ANY({2})
                                                        AND NOT EXISTS (SELECT FROM stats WHERE player_id = s."{{nameof(MemberAchievementStat.PlayerId)}}"
                                                            AND achievement_id = s."{{nameof(MemberAchievementStat.AchievementId)}}")
                                                ), updated_balances AS (
                                                    MERGE INTO "{{nameof(ServerDbContext.MemberCategoryXp)}}" b USING balances i
                                                    ON b."{{nameof(MemberCategoryXp.GuildId)}}" = {0} AND b."{{nameof(MemberCategoryXp.ContextId)}}" = {1}
                                                        AND b."{{nameof(MemberCategoryXp.PlayerId)}}" = i.player_id
                                                        AND b."{{nameof(MemberCategoryXp.CategoryId)}}" = i.category_id
                                                    WHEN MATCHED AND b."{{nameof(MemberCategoryXp.Xp)}}" IS DISTINCT FROM i.xp
                                                        THEN UPDATE SET "{{nameof(MemberCategoryXp.Xp)}}" = i.xp
                                                    WHEN NOT MATCHED THEN INSERT (
                                                        "{{nameof(MemberCategoryXp.GuildId)}}", "{{nameof(MemberCategoryXp.ContextId)}}",
                                                        "{{nameof(MemberCategoryXp.PlayerId)}}", "{{nameof(MemberCategoryXp.CategoryId)}}", "{{nameof(MemberCategoryXp.Xp)}}")
                                                        VALUES ({0}, {1}, i.player_id, i.category_id, i.xp)
                                                ), removed_balances AS (
                                                    DELETE FROM "{{nameof(ServerDbContext.MemberCategoryXp)}}" b
                                                    WHERE b."{{nameof(MemberCategoryXp.GuildId)}}" = {0} AND b."{{nameof(MemberCategoryXp.ContextId)}}" = {1}
                                                        AND b."{{nameof(MemberCategoryXp.PlayerId)}}" = ANY({2})
                                                        AND NOT EXISTS (SELECT FROM balances WHERE player_id = b."{{nameof(MemberCategoryXp.PlayerId)}}"
                                                            AND category_id = b."{{nameof(MemberCategoryXp.CategoryId)}}")
                                                )
                                                UPDATE "{{nameof(ServerDbContext.ContextMembers)}}" m SET "{{nameof(ContextMember.Xp)}}" = input.xp
                                                FROM unnest({2}, {3}) AS input(player_id, xp)
                                                WHERE m."{{nameof(ContextMember.GuildId)}}" = {0} AND m."{{nameof(ContextMember.ContextId)}}" = {1}
                                                    AND m."{{nameof(ContextMember.PlayerId)}}" = input.player_id
                                                """;

    public Task ExecuteAsync(
        PlayerId playerId, GuildId guildId, ContextId contextId, CancellationToken token = default)
        => ExecuteBatchAsync([playerId], guildId, contextId, token);

    internal Task ExecuteBatchAsync(
        PlayerId[] playerIds, GuildId guildId, ContextId contextId, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (pipeline: this, playerIds, guildId, contextId),
            static (state, token) => state.pipeline.RecalculateAsync(
                state.playerIds, state.guildId, state.contextId, token), token);

    private async Task RecalculateAsync(
        PlayerId[] playerIds, GuildId guildId, ContextId contextId, CancellationToken token)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("Recalculating progression for {Count} players in context {ContextId}", playerIds.Length,
                contextId);

        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);

        dbContext.ChangeTracker.Clear();
        var locked = await MemberStatsPipeline.LockMembersAsync(dbContext, guildId, contextId, playerIds, token);

        await RecalculateLockedAsync(locked, guildId, contextId, token);
        await transaction.CommitAsync(token);
    }

    // The caller holds the member row locks in a repeatable-read transaction.
    internal async Task RecalculateLockedAsync(
        PlayerId[] members, GuildId guildId, ContextId contextId, CancellationToken token)
    {
        if (members.Length == 0) return;

        var achievements = await dbContext.Achievements
            .Where(x => x.ContextId == contextId)
            .OrderBy(x => x.Id)
            .Select(x => new ProgressionRule(
                x.Id, x.CompletionXp, x.CompletionXpCategoryId,
                x.PrerequisiteGroups
                    .Select(g => new PrerequisiteGroup(g.RequiredCount, g.Prerequisites
                        .Select(prerequisite => prerequisite.RequiredAchievementId)
                        .ToArray()))
                    .ToArray(),
                x is PassAchievement ? ((PassAchievement)x).PerPassXp : null,
                x is XpThresholdAchievement ? ((XpThresholdAchievement)x).RequiredXp : null,
                x is XpThresholdAchievement
                    ? ((XpThresholdAchievement)x).RequiredXpCategoryId
                    : null,
                x is PassAchievement ? ((PassAchievement)x).RequiredPassCount : null))
            .AsSingleQuery()
            .ToArrayAsync(token);

        var passes = achievements.Any(achievement => achievement.RequiredPassCount.HasValue)
            ? await CountPassesAsync(members, contextId, token)
            : [];
        var hasXp = achievements.Any(achievement =>
            achievement.PerPassXp.HasValue
            || achievement.CompletionXp > default(Xp)
            || achievement.RequiredXp.HasValue);
        var stats = new List<Progress>();
        var balances = new List<Balance>();
        var xp = Array.ConvertAll(members, playerId => (float?)CalculateProgression(playerId, achievements,
            passes, hasXp, stats, balances, token));

        await dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(SaveProgressionSql,
            guildId.Value, contextId.Value, Array.ConvertAll(members, static id => id.Value), xp,
            stats.Select(x => x.PlayerId.Value).ToArray(), stats.Select(x => x.Id.Value).ToArray(),
            stats.Select(x => x.PassCount).ToArray(), stats.Select(x => x.IsEarned).ToArray(),
            balances.Select(x => x.PlayerId.Value).ToArray(), balances.Select(x => x.Id.Value).ToArray(),
            balances.Select(x => (float)x.Amount).ToArray()), token);
    }

    private async Task<Dictionary<(PlayerId, AchievementId), PassCounts>> CountPassesAsync(
        PlayerId[] playerIds, ContextId contextId, CancellationToken token)
    {
        // A pass page holds at most 128 distinct player IDs per map. Read more of these compact
        // groups per scan, but keep the potentially much larger pool/category join in small batches.
        const int passPageSize = 16_384;
        const int matchBatchSize = 512;
        var counts = new Dictionary<(PlayerId, AchievementId), PassCounts>();
        var cursor = new RankedMapId(0);

        while (true)
        {
            // Map eligibility depends only on the context. Match each map once for all players in this batch.
            var boundary = cursor;
            var passes = await dbContext.RankedScores
                .Where(RankedScoreExtensions.IsValidPassesExpression)
                .Where(x =>
                    x.ContextId == contextId
                    && x.RankedMapId > boundary
                    && ((IEnumerable<PlayerId>)playerIds).Contains(x.PlayerId))
                .GroupBy(x => x.RankedMapId)
                .OrderBy(group => group.Key)
                .Take(passPageSize)
                .Select(group => new
                {
                    MapId = group.Key,
                    // Read PostgreSQL integer arrays directly, avoiding a value converter per element.
                    Players = EF.Functions.ArrayAgg(group.Select(x => (int)x.PlayerId).Distinct())
                })
                .ToArrayAsync(token);

            if (passes.Length == 0) break;

            foreach (var batch in passes.Chunk(matchBatchSize))
            {
                var players = batch.ToDictionary(x => x.MapId,
                    x => Array.ConvertAll(x.Players, static id => new PlayerId(id)));
                var mapIds = players.Keys.ToArray();
                var matches =
                    from map in dbContext.RankedMaps
                    from achievement in dbContext.Achievements.OfType<PassAchievement>()
                    where map.ContextId == contextId
                          && ((IEnumerable<RankedMapId>)mapIds).Contains(map.Id)
                          && achievement.ContextId == contextId
                          && AchievementMapPool.Matches.Invoke(achievement, map)
                    select new
                    {
                        MapId = map.Id, AchievementId = achievement.Id,
                        Categories = map.Categories
                            .Where(category => achievement.PerPassXp != null
                                               && AchievementMapPool.RewardsCategory.Invoke(achievement, category))
                            .Select(category => category.Id)
                            .ToArray()
                    };

                await foreach (var match in matches.AsSingleQuery().AsAsyncEnumerable().WithCancellation(token))
                foreach (var player in players[match.MapId])
                {
                    var key = (player, match.AchievementId);

                    if (!counts.TryGetValue(key, out var count))
                        counts[key] = count = new PassCounts();

                    count.Total++;
                    foreach (var category in match.Categories)
                        count.Categories[category] = count.Categories.GetValueOrDefault(category) + 1;
                }
            }

            if (passes.Length < passPageSize) break;
            cursor = passes[^1].MapId;
        }

        return counts;
    }

    private static Xp? CalculateProgression(
        PlayerId playerId, ProgressionRule[] achievements, Dictionary<(PlayerId, AchievementId), PassCounts> passes,
        bool hasXp, List<Progress> stats, List<Balance> balances, CancellationToken token)
    {
        var categoryXp = new Dictionary<CategoryId, double>();
        var earned = new HashSet<AchievementId>();
        double contextXp = 0;

        foreach (var achievement in achievements)
        {
            if (achievement.RequiredXpCategoryId is { } categoryId)
                categoryXp.TryAdd(categoryId, 0);

            if (achievement.PerPassXp is not { } perPassXp
                || !passes.TryGetValue((playerId, achievement.Id), out var counts)) continue;

            var amount = (double)(float)perPassXp;

            contextXp += amount * counts.Total;
            foreach (var (category, count) in counts.Categories)
                categoryXp[category] = categoryXp.GetValueOrDefault(category) + amount * count;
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
            var count = PassCount(achievement);
            var isEarned = earned.Contains(achievement.Id);

            if (isEarned || count > 0)
                stats.Add(new Progress(playerId, achievement.Id, count > 0 ? count : null, isEarned));
        }

        foreach (var (category, amount) in categoryXp)
            balances.Add(new Balance(playerId, category, ToXp(amount)));

        return hasXp ? ToXp(contextXp) : null;

        int PassCount(ProgressionRule achievement)
            => passes.GetValueOrDefault((playerId, achievement.Id))?.Total ?? 0;

        bool MeetsRequirement(ProgressionRule achievement)
            => achievement switch
            {
                { RequiredXp: { } xp } => ToXp(achievement.RequiredXpCategoryId is { } category
                    ? categoryXp.GetValueOrDefault(category)
                    : contextXp) >= xp,
                { RequiredPassCount: { } count } => PassCount(achievement) >= count,
                _ => true
            };
    }

    private static Xp ToXp(double amount) => Xp.CreateUnsafe((float)Math.Min(amount, Xp.MaxValue)).Value;

    private sealed record ProgressionRule(
        AchievementId Id,
        Xp CompletionXp,
        CategoryId? CompletionXpCategoryId,
        PrerequisiteGroup[] PrerequisiteGroups,
        Xp? PerPassXp,
        Xp? RequiredXp,
        CategoryId? RequiredXpCategoryId,
        uint? RequiredPassCount);

    private sealed record PrerequisiteGroup(int RequiredCount, AchievementId[] AchievementIds);

    private readonly record struct Progress(PlayerId PlayerId, AchievementId Id, int? PassCount, bool IsEarned);

    private readonly record struct Balance(PlayerId PlayerId, CategoryId Id, Xp Amount);

    private sealed class PassCounts
    {
        public int Total { get; set; }
        public Dictionary<CategoryId, int> Categories { get; } = [];
    }
}