using System.Data;
using System.Drawing;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using AchievementDeletionConflict =
    GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses.AchievementDeletionConflict;
using DeletionReference = GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses.DeletionReference;
using AchievementEdit = GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses.AchievementEdit;
using ServerAchievementInfo = GuildSaber.Database.Models.Server.Guilds.Achievements.AchievementInfo;

namespace GuildSaber.Api.Features.Guilds.Achievements.Services;

public sealed class AchievementService(
    ServerDbContext dbContext,
    IBackgroundTaskQueue taskQueue,
    IServiceScopeFactory scopeFactory)
{
    private const string _lockContextSql =
        $$"""
          SELECT 1 FROM "{{nameof(ServerDbContext.Contexts)}}" WHERE "{{nameof(Context.Id)}}" = {0} FOR NO KEY UPDATE
          """;

    public closed record SaveError
    {
        public sealed record NotFound : SaveError;
        public sealed record ValidationFailure(string Field, string Message) : SaveError;
    }

    public closed record DeletionResult
    {
        public sealed record Deleted(ContextId? TargetContextId = null) : DeletionResult;
        public sealed record SyncTarget : DeletionResult;
        public sealed record NotFound : DeletionResult;
        public sealed record Blocked(string Code, DeletionReference[] References) : DeletionResult;
    }

    public Task<Result<AchievementEdit, SaveError>> CreateAsync(
        ContextId contextId, SaveAchievement request, CancellationToken token)
        => SaveAsync(contextId, null, request, token);

    public Task<Result<AchievementEdit, SaveError>> UpdateAsync(
        ContextId contextId, AchievementId achievementId, SaveAchievement request, CancellationToken token)
        => SaveAsync(contextId, achievementId, request, token);

    private async Task<Result<AchievementEdit, SaveError>> SaveAsync(
        ContextId contextId, AchievementId? achievementId, SaveAchievement request, CancellationToken token)
    {
        var result = await WithContextLockAsync(contextId, (service: this, contextId, achievementId, request),
            static (state, token) => state.service.SaveUnderLockAsync(
                state.contextId, state.achievementId, state.request, token), token);
        if (!result.TryGetValue(out var saved, out var error))
            return Failure<AchievementEdit, SaveError>(error);

        if (saved.RefreshStats)
            await QueueStatsRefreshAsync(contextId);

        return Success<AchievementEdit, SaveError>(saved.Achievement);
    }

    private async Task<Result<(AchievementEdit Achievement, bool RefreshStats), SaveError>> SaveUnderLockAsync(
        ContextId contextId, AchievementId? achievementId, SaveAchievement request, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        if (achievementId is null && !await dbContext.Contexts.AnyAsync(x => x.Id == contextId, token))
            return new SaveError.NotFound();

        var achievement = achievementId is { } id
            ? await dbContext.Achievements.AsTracking().AsSplitQuery()
                .Include(x => x.PrerequisiteGroups).ThenInclude(x => x.Prerequisites)
                .Include(x => ((PassAchievement)x).PoolCategories)
                .SingleOrDefaultAsync(x => x.ContextId == contextId && x.Id == id, token)
            : null;
        if (achievementId.HasValue && achievement is null)
            return new SaveError.NotFound();

        var groups = request.PrerequisiteGroups ?? [];
        for (var i = 0; i < groups.Length; i++)
        {
            var group = groups[i];
            if (group is null || group.AchievementIds is null || group.RequiredCount < 1
                || group.RequiredCount > group.AchievementIds.Length)
                return new SaveError.ValidationFailure($"prerequisiteGroups[{i}].requiredCount",
                    "Required count must be between one and the number of selected achievements.");
            if (group.AchievementIds.Distinct().Count() != group.AchievementIds.Length
                || achievementId is { } self && group.AchievementIds.Contains(self))
                return new SaveError.ValidationFailure($"prerequisiteGroups[{i}].achievementIds",
                    "Select distinct prerequisite achievements other than this achievement.");
        }

        var prerequisiteIds = groups.SelectMany(x => x.AchievementIds).Distinct().ToArray();
        if (prerequisiteIds.Length != 0 && prerequisiteIds.Length != await dbContext.Achievements.CountAsync(
                x => x.ContextId == contextId && ((IEnumerable<AchievementId>)prerequisiteIds).Contains(x.Id), token))
            return new SaveError.ValidationFailure("prerequisiteGroups",
                "Prerequisite achievements must belong to this context.");

        if (request.Requirement is Requirement.DiffStar { MaxStar: { } maxDiff } diff && maxDiff <= diff.MinStar
            || request.Requirement is Requirement.AccStar { MaxStar: { } maxAcc } acc && maxAcc <= acc.MinStar)
            return new SaveError.ValidationFailure("requirement.maxStar",
                "The upper star bound must exceed the lower bound.");

        var (match, poolIds) = (request.Requirement as Requirement.Pass)?.CategoryFilter switch
        {
            CategoryFilter.AnySelected filter => (MapPoolCategoryMatch.AnySelected, filter.CategoryIds),
            CategoryFilter.AllSelected filter => (MapPoolCategoryMatch.AllSelected, filter.CategoryIds),
            CategoryFilter.AnyTagged => (MapPoolCategoryMatch.AnyTagged, Array.Empty<CategoryId>()),
            CategoryFilter.Uncategorized => (MapPoolCategoryMatch.Uncategorized, Array.Empty<CategoryId>()),
            _ => (MapPoolCategoryMatch.AllMaps, Array.Empty<CategoryId>())
        };
        if (match is MapPoolCategoryMatch.AnySelected or MapPoolCategoryMatch.AllSelected
            && (poolIds is not { Length: > 0 } || poolIds.Distinct().Count() != poolIds.Length))
            return new SaveError.ValidationFailure("requirement.categoryFilter.categoryIds",
                "Select distinct categories.");

        var poolCategories = poolIds.Length == 0
            ? []
            : await dbContext.Categories.AsTracking()
                .Where(x => x.ContextId == contextId && ((IEnumerable<CategoryId>)poolIds).Contains(x.Id))
                .ToArrayAsync(token);
        if (poolCategories.Length != poolIds.Length)
            return new SaveError.ValidationFailure("requirement.categoryFilter.categoryIds",
                "Pool categories must belong to this context.");

        if (request.Requirement is Requirement.XpThreshold { RequiredXpCategoryId: { } thresholdCategory }
            && !await dbContext.Categories.AnyAsync(x => x.ContextId == contextId && x.Id == thresholdCategory, token))
            return new SaveError.ValidationFailure("requirement.requiredXpCategoryId",
                "The XP balance must belong to this context.");
        if (request.CompletionReward?.CategoryId is { } rewardCategory
            && !await dbContext.Categories.AnyAsync(x => x.ContextId == contextId && x.Id == rewardCategory, token))
            return new SaveError.ValidationFailure("completionReward.categoryId",
                "The reward category must belong to this context.");

        var info = new ServerAchievementInfo(request.Info.Name, Color.FromArgb(request.Info.Color));
        var bindings = new AchievementDiscordBindings(request.DiscordBindings?.RoleId);
        var completionXp = request.CompletionReward?.Amount ?? default;
        var refreshStats = achievement is null;
        if (achievement is null)
        {
            achievement = request.Requirement switch
            {
                Requirement.RankedMapList rule => new RankedMapListAchievement(default, contextId, info, bindings,
                    completionXp, rule.RequiredPassCount),
                Requirement.DiffStar rule => new DiffStarAchievement(default, contextId, info, bindings, completionXp,
                    rule.MinStar, rule.RequiredPassCount),
                Requirement.AccStar rule => new AccStarAchievement(default, contextId, info, bindings, completionXp,
                    rule.MinStar, rule.RequiredPassCount),
                Requirement.XpThreshold rule => new XpThresholdAchievement(default, contextId, info, bindings,
                    completionXp, rule.RequiredXp),
                Requirement.Milestone => new MilestoneAchievement(default, contextId, info, bindings, completionXp)
            };
            dbContext.Achievements.Add(achievement);
        }

        switch (achievement, request.Requirement)
        {
            case (DiffStarAchievement entity, Requirement.DiffStar rule):
                refreshStats |= entity.MinStar != rule.MinStar || entity.MaxStar != rule.MaxStar;
                if (refreshStats || entity.Info != info || entity.DiscordBindings != bindings)
                    entity.SyncLegacyDefinition = false;
                entity.MinStar = rule.MinStar;
                entity.MaxStar = rule.MaxStar;
                break;
            case (AccStarAchievement entity, Requirement.AccStar rule):
                refreshStats |= entity.MinStar != rule.MinStar || entity.MaxStar != rule.MaxStar;
                entity.MinStar = rule.MinStar;
                entity.MaxStar = rule.MaxStar;
                break;
            case (XpThresholdAchievement entity, Requirement.XpThreshold rule):
                refreshStats |= entity.RequiredXp != rule.RequiredXp ||
                                entity.RequiredXpCategoryId != rule.RequiredXpCategoryId;
                entity.RequiredXp = rule.RequiredXp;
                entity.RequiredXpCategoryId = rule.RequiredXpCategoryId;
                break;
            case (RankedMapListAchievement, Requirement.RankedMapList):
            case (MilestoneAchievement, Requirement.Milestone):
                break;
            default:
                return new SaveError.ValidationFailure("requirement.type", "The requirement type cannot be changed.");
        }

        if (achievement is PassAchievement pass && request.Requirement is Requirement.Pass passRule)
        {
            refreshStats |= pass.RequiredPassCount != passRule.RequiredPassCount
                            || pass.PerPassXp != passRule.PerPassXp || pass.CategoryMatch != match;
            pass.RequiredPassCount = passRule.RequiredPassCount;
            pass.PerPassXp = passRule.PerPassXp;
            pass.CategoryMatch = match;
            if (!pass.PoolCategories.Select(x => x.Id).ToHashSet().SetEquals(poolIds))
            {
                refreshStats = true;
                pass.PoolCategories.Clear();
                foreach (var category in poolCategories)
                    pass.PoolCategories.Add(category);
            }
        }

        var unmatchedGroups = achievement.PrerequisiteGroups.OrderBy(x => x.Id).ToList();
        var groupsChanged = false;
        foreach (var group in groups)
        {
            var ids = group.AchievementIds.ToHashSet();
            var matchingIndex = unmatchedGroups.FindIndex(x => x.RequiredCount == group.RequiredCount
                                                               && x.Prerequisites.Count == ids.Count
                                                               && x.Prerequisites.All(p
                                                                   => ids.Contains(p.RequiredAchievementId)));
            if (matchingIndex >= 0)
            {
                unmatchedGroups.RemoveAt(matchingIndex);
                continue;
            }

            groupsChanged = true;
            achievement.PrerequisiteGroups.Add(new AchievementPrerequisiteGroup
            {
                ContextId = contextId,
                RequiredCount = group.RequiredCount,
                Prerequisites = group.AchievementIds.Select(id => new AchievementPrerequisite
                {
                    ContextId = contextId,
                    RequiredAchievementId = id
                }).ToList()
            });
        }

        dbContext.AchievementPrerequisiteGroups.RemoveRange(unmatchedGroups);
        foreach (var group in unmatchedGroups)
            achievement.PrerequisiteGroups.Remove(group);

        groupsChanged |= unmatchedGroups.Count != 0;
        if (groupsChanged && achievement is DiffStarAchievement imported)
            imported.SyncLegacyPrerequisite = false;

        refreshStats |= groupsChanged || achievement.CompletionXp != completionXp
                                      || achievement.CompletionXpCategoryId != request.CompletionReward?.CategoryId;
        achievement.Info = info;
        achievement.DiscordBindings = bindings;
        achievement.HideUntilEarned = request.HideUntilEarned;
        achievement.ExcludeFromRankedMaps = request.ExcludeFromRankedMaps;
        achievement.CompletionXp = completionXp;
        achievement.CompletionXpCategoryId = request.CompletionReward?.CategoryId;
        await dbContext.SaveChangesAsync(token);

        return (achievement.MapEdit(), refreshStats);
    }

    public async Task<DeletionResult> DeleteAsync(ContextId contextId, AchievementId achievementId,
                                                  CancellationToken token)
    {
        var result = await WithContextLockAsync(contextId, (service: this, contextId, achievementId),
            static (state, token) => state.service.DeleteAchievementUnderLockAsync(
                state.contextId, state.achievementId, token), token);
        if (result is DeletionResult.Deleted)
            await QueueStatsRefreshAsync(contextId);
        return result;
    }

    private async Task<DeletionResult> DeleteAchievementUnderLockAsync(ContextId contextId, AchievementId id,
                                                                       CancellationToken token)
    {
        var achievement = dbContext.Achievements.Where(x => x.ContextId == contextId && x.Id == id);
        if (!await achievement.AnyAsync(token)) return new DeletionResult.NotFound();

        var references = new List<DeletionReference>();
        references.AddRange((await dbContext.Achievements.Where(x => x.ContextId == contextId && x.Id != id)
            .SelectMany(x => x.PrerequisiteGroups.Where(g => g.Prerequisites.Any(p => p.RequiredAchievementId == id))
                .Select(g => new { x.Id, x.Info.Name, GroupId = g.Id }))
            .ToArrayAsync(token)).Select(x => new DeletionReference.Prerequisite(x.Id, x.Name, x.GroupId, [id])));
        references.AddRange(await dbContext.AchievementLines.Where(x => x.ContextId == contextId
                                                                        && x.Checkpoints.Any(c
                                                                            => c.AchievementId == id))
            .Select(x => new DeletionReference.LineCheckpoint(x.Id, x.Name)).ToArrayAsync(token));
        references.AddRange(await dbContext.ContextProfileItems
            .Where(x => x.ContextId == contextId && x.AchievementId == id)
            .Select(x => new DeletionReference.DefaultProfileItem(x.Position)).ToArrayAsync(token));
        if (references.Count != 0)
            return new DeletionResult.Blocked(references.Any(x => x is DeletionReference.Prerequisite)
                ? AchievementDeletionConflict.ErrorCode
                : AchievementDeletionConflict.AchievementInUse, references.ToArray());

        await dbContext.MemberProfileItems.Where(x => x.ContextId == contextId && x.AchievementId == id)
            .ExecuteDeleteAsync(token);
        await achievement.ExecuteDeleteAsync(token);
        return new DeletionResult.Deleted();
    }

    public async Task<DeletionResult> DeleteCategoryAsync(ContextId contextId, CategoryId categoryId,
                                                          CancellationToken token)
    {
        var result = await WithCategoryLockAsync(contextId, (service: this, contextId, categoryId),
            static (state, token)
                => state.service.DeleteCategoryUnderLockAsync(state.contextId, state.categoryId, token), token);
        if (result is DeletionResult.Deleted(var targetId))
        {
            await QueueStatsRefreshAsync(contextId);
            if (targetId is { } target)
                await QueueStatsRefreshAsync(target);
        }

        return result;
    }

    private async Task<DeletionResult> DeleteCategoryUnderLockAsync(
        ContextId contextId, CategoryId categoryId, CancellationToken token)
    {
        var sync = await ContextSyncService.GetForWriteAsync(dbContext, contextId, token);
        if (sync?.TargetContextId == contextId)
            return new DeletionResult.SyncTarget();

        if (!await dbContext.Categories.AnyAsync(x => x.ContextId == contextId && x.Id == categoryId, token))
            return new DeletionResult.NotFound();

        if (await GetCategoryBlockersAsync(contextId, categoryId, token) is { } blocked)
            return blocked;

        if (sync is not null)
        {
            await LockContextAsync(dbContext, sync.TargetContextId, token);
            var copy = dbContext.Categories.Where(x
                => x.ContextId == sync.TargetContextId && x.SourceCategoryId == categoryId);
            var copyId = await copy.Select(x => x.Id).SingleAsync(token);
            if (await GetCategoryBlockersAsync(sync.TargetContextId, copyId, token) is { } targetBlocked)
                return targetBlocked;

            await copy.ExecuteDeleteAsync(token);
        }

        await dbContext.Categories.Where(x => x.ContextId == contextId && x.Id == categoryId).ExecuteDeleteAsync(token);
        return new DeletionResult.Deleted(sync?.TargetContextId);
    }

    private async Task<DeletionResult.Blocked?> GetCategoryBlockersAsync(
        ContextId contextId, CategoryId categoryId, CancellationToken token)
    {
        var achievements = dbContext.Achievements.Where(x => x.ContextId == contextId);
        var references = new List<DeletionReference>();
        references.AddRange(await achievements.OfType<PassAchievement>()
            .Where(x => x.PoolCategories.Any(category => category.Id == categoryId))
            .Select(x => new DeletionReference.MapPoolCategory(x.Id, x.Info.Name, categoryId))
            .ToArrayAsync(token));
        references.AddRange(await achievements.OfType<XpThresholdAchievement>()
            .Where(x => x.RequiredXpCategoryId == categoryId)
            .Select(x => new DeletionReference.RequiredXpCategory(x.Id, x.Info.Name, categoryId))
            .ToArrayAsync(token));
        references.AddRange(await achievements.Where(x => x.CompletionXpCategoryId == categoryId)
            .Select(x => new DeletionReference.CompletionXpCategory(x.Id, x.Info.Name, categoryId))
            .ToArrayAsync(token));
        if (references.Count != 0)
            return new DeletionResult.Blocked(references.Any(x => x is DeletionReference.MapPoolCategory)
                ? AchievementDeletionConflict.MapPoolErrorCode
                : AchievementDeletionConflict.CategoryInUse, references.ToArray());

        return null;
    }

    internal static Task LockContextAsync(ServerDbContext dbContext, ContextId contextId, CancellationToken token)
        => dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(_lockContextSql, contextId.Value), token);

    internal Task<T> WithContextLockAsync<TState, T>(
        ContextId contextId, TState state, Func<TState, CancellationToken, Task<T>> operation, CancellationToken token)
        => WithContextLockAsync(contextId, state, operation, IsolationLevel.ReadCommitted, token);

    // Category edits must serialize with activation, including when a context has no categories yet.
    internal Task<T> WithCategoryLockAsync<TState, T>(
        ContextId contextId, TState state, Func<TState, CancellationToken, Task<T>> operation, CancellationToken token)
        => WithContextLockAsync(contextId, state, operation, IsolationLevel.Serializable, token);

    private Task<T> WithContextLockAsync<TState, T>(
        ContextId contextId, TState state, Func<TState, CancellationToken, Task<T>> operation,
        IsolationLevel isolationLevel, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteInTransactionAsync(
            (dbContext, contextId, state, operation, transactionId: new StrongBox<string?>()),
            operation: static async (args, token) =>
            {
                await LockContextAsync(args.dbContext, args.contextId, token);
                var result = await args.operation(args.state, token);
                args.transactionId.Value = await args.dbContext.Database.SqlQuery<string?>($"""
                     SELECT pg_current_xact_id_if_assigned()::text AS "Value"
                     """).SingleAsync(token);
                return result;
            },
            verifySucceeded: static async (args, token) =>
            {
                if (args.transactionId.Value is not { } transactionId) return true;

                // Wait for the original transaction to release its lock before checking the commit outcome.
                await LockContextAsync(args.dbContext, args.contextId, token);

                var status = await args.dbContext.Database.SqlQuery<string?>(
                    $"""
                     SELECT pg_xact_status(CAST({transactionId} AS xid8)) AS "Value"
                     """).SingleAsync(token);
                return status switch
                {
                    "committed" => true,
                    "aborted" => false,
                    _ => throw new InvalidOperationException("The achievement write transaction outcome is unknown.")
                };
            }, isolationLevel, token);

    internal ValueTask QueueStatsRefreshAsync(ContextId contextId)
        => taskQueue.QueueBackgroundWorkItemAsync(async cancellationToken =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            var context = await database.Contexts.FirstOrDefaultAsync(x => x.Id == contextId, cancellationToken);

            if (context is null) return;

            await scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>().ExecuteAsync(context,
                database.ContextMembers.Where(x => x.ContextId == contextId).Select(x => x.PlayerId),
                refreshPoints: false, token: cancellationToken);
        });
}