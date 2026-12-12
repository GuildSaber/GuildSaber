using System.Data;
using System.Drawing;
using System.Linq.Expressions;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Lines;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.Guilds.Contexts.Categories;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.MapRequests.Services;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Common.Services.LegacyGuildSaber;
using GuildSaber.Common.Services.LegacyGuildSaber.Models;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Mappers;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Profiles;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;
using LegacyLevelId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingLevel.LegacyLevelId;
using static GuildSaber.Api.Features.MapRequests.Http.MapProposalRequests;
using CreateResponse = GuildSaber.Api.Features.MapRequests.Services.MapProposalDraftService.CreateResponse;
using LegacyImport = GuildSaber.Api.Features.MapRequests.Services.MapProposalDraftService.LegacyImport;
using RetainedVersion = GuildSaber.Api.Features.MapRequests.Services.MapProposalDraftService.RetainedVersion;
using RankedDifficultyData =
    GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.PagedRankedDifficulties.RankedDifficultyData;
using RankingCategory = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory;
using RankingLevel = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingLevel;

namespace GuildSaber.Api.Features.LegacyGS.Pipelines;

public class LegacyGuildSaberMapImportPipeline(
    ServerDbContext dbContext,
    LegacyGuildSaberApi legacyGuildSaberApi,
    MapProposalDraftService draftService,
    MapProposalService proposalService,
    MapProposalReviewService reviewService,
    ApplyMapProposalPipeline applyPipeline,
    MemberStatsPipeline memberStatsPipeline,
    AchievementService achievementService,
    ILogger<LegacyGuildSaberMapImportPipeline> logger)
{
    private const int LeaderboardScoreImportThreshold = 1000;

    private readonly record struct LegacyAchievementKey(
        LegacyLevelId LegacyLevelId,
        LegacyCategoryId LegacyCategoryId);

    public async Task ExecuteAsync(GuildId guildId, ContextId contextId, CancellationToken token)
    {
        if (!await dbContext.Contexts.AnyAsync(x => x.Id == contextId && x.GuildId == guildId
                                                                      && x.Type == Context.EContextType.Default, token))
            return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Starting legacy GuildSaber map import for guild {GuildId}", guildId);

        if (await SyncLegacyDefinitionsAsync(guildId, contextId, token) is not { } definitions)
            return;

        HashSet<ContextId> affectedContexts = [contextId];
        try
        {
            var request = new LegacyGuildSaberApi.PaginatedRequestOptions<RankedMapsSortBy>
            {
                Page = 1,
                PageSize = 10,
                MaxPage = int.MaxValue,
                SortBy = RankedMapsSortBy.EditedTime,
                Reverse = true
            };

            var (categoryDict, legacyRatings) = definitions;

            var existingLegacyRanks = await dbContext.RankedMaps
                .Where(x => x.ContextId == contextId && x.Thread.IsLegacyImport)
                .Select(x => new { x.Id, HasUnboundCategory = x.Categories.Any(tag => tag.LegacyCategoryId == null) })
                .ToArrayAsync(token);

            var rankedMapIdsToRemove = existingLegacyRanks.Where(x => !x.HasUnboundCategory).Select(x => x.Id)
                .ToHashSet();
            var fetchLeaderboardScores = existingLegacyRanks.Length >= LeaderboardScoreImportThreshold;

            await foreach (var guildRankedMapsResult in legacyGuildSaberApi.GetGuildRankedMaps(guildId, request, token))
            {
                if (!guildRankedMapsResult.TryGetValue(out var guildRankedMaps, out var error))
                {
                    logger.LogWarning("Skipping deletion of unseen legacy rankings: {Error}", error);
                    return;
                }

                foreach (var rankedMap in guildRankedMaps.Where(x => x.BeatSaverId is not null))
                foreach (var difficulty in rankedMap.Difficulties.Where(x => x.GameModeName is not null))
                {
                    var key = rankedMap.BeatSaverId!.Value;
                    var hash = rankedMap.BeatSaverHash;
                    var primary = new MapVersionInput(new SongReference.ByHash(hash), difficulty.GameModeName!,
                        difficulty.BeatSaverDifficultyValue, "Standard", 0);
                    var matches = MatchesLegacyDifficulty(key, primary);

                    Expression<Func<MapVersion, bool>> isPrimary = version =>
                        matches.Invoke(version.SongDifficulty)
                        && EF.Functions.ILike(version.SongDifficulty.Song.Hash, hash)
                        && dbContext.PlayModes.Any(mode
                            => mode.Id == version.PlayModeId && mode.Name == primary.PlayMode);

                    var existingRankedMaps = await dbContext.RankedMaps
                        .Where(x => x.GuildId == guildId && x.ContextId == contextId && x.Thread.IsLegacyImport)
                        .Where(x => x.MapVersions.Any(version => matches.Invoke(version.SongDifficulty)))
                        .OrderBy(x => x.Id)
                        .Select(x => new
                        {
                            x.Id, x.ThreadId, x.Rating, x.Requirements,
                            HasUnboundCategory = x.Categories.Any(tag => tag.LegacyCategoryId == null),
                            CategoryIds = x.Categories.Select(tag => tag.Id).ToArray(),
                            AchievementIds = x.Achievements.Select(achievement => achievement.Id).ToArray(),
                            HasCurrentPrimary = RankedMapMappers.VersionsInDisplayOrder.Invoke(x)
                                .Select(v => isPrimary.Invoke(v)).First()
                        })
                        .ToArrayAsync(token);

                    // A difficulty may intentionally occur in multiple rankings. Do not merge or remove duplicates here.
                    foreach (var existing in existingRankedMaps)
                        rankedMapIdsToRemove.Remove(existing.Id);

                    if (existingRankedMaps.Any(x => x.HasUnboundCategory))
                    {
                        logger.LogWarning(
                            "Skipping legacy map {BeatSaverKey} in context {ContextId} because it has a category with no legacy ID.",
                            key, contextId);
                        continue;
                    }

                    if (existingRankedMaps.Length == 0 && await WasUnrankedAsync(contextId, matches, token))
                        continue;

                    if (!legacyRatings.TryGetValue(difficulty.LevelId, out var difficultyStar))
                    {
                        logger.LogWarning(
                            "Legacy map {BeatSaverKey} has unknown level {LevelId} in context {ContextId}.",
                            key, difficulty.LevelId, contextId);
                        return;
                    }

                    CategoryId[] categoryIds = [];
                    if (difficulty.GuildCategoryId is { Value: not 0 } categoryId)
                    {
                        if (!categoryDict.TryGetValue(categoryId, out var category))
                        {
                            logger.LogWarning(
                                "Legacy map {BeatSaverKey} has unknown category {CategoryId} in context {ContextId}.",
                                key, categoryId, contextId);
                            return;
                        }

                        categoryIds = [category.Id];
                    }

                    var requirements = MapRequirements(difficulty);
                    var current = existingRankedMaps.FirstOrDefault();
                    if (current is { HasCurrentPrimary: true }
                        && current.Requirements.Map() == requirements
                        && current.CategoryIds.ToHashSet().SetEquals(categoryIds)
                        && Math.Abs(current.Rating.DiffStar.Value - difficultyStar.Value) <= 0.01f)
                        continue;

                    var retained = current is null
                        ? []
                        : await GetRetainedVersionsAsync(current.Id, isPrimary, token);
                    var proposalRequest = new CreateDraft.Rank(
                        MapVersions: [primary],
                        Requirements: requirements,
                        //TODO: Remove for production. Bypass BeatLeader ExMachina for the legacy import.
                        Rating: new RankedMapRequests.ManualRating(difficultyStar, current?.Rating.AccStar.Value ?? 0),
                        CategoryIds: categoryIds,
                        AchievementIds: current?.AchievementIds ?? []);
                    var import = new LegacyImport(key, proposalRequest, retained);

                    await ImportProposalAsync(contextId, current?.ThreadId, import, fetchLeaderboardScores,
                        affectedContexts, token);
                }
            }

            if (rankedMapIdsToRemove.Count > 0)
            {
                if (logger.IsEnabled(LogLevel.Information))
                    logger.LogInformation(
                        "Removing {Count} ranked maps that are no longer present on legacy GuildSaber for guild {GuildId}",
                        rankedMapIdsToRemove.Count, guildId);

                var (affectedRows, targetId) = await RemoveUnseenRankingsAsync(contextId, rankedMapIdsToRemove, token);
                if (targetId.HasValue)
                    affectedContexts.Add(targetId.Value);

                if (affectedRows != rankedMapIdsToRemove.Count)
                    logger.LogWarning(
                        "Expected to delete {ExpectedCount} ranked maps but actually deleted {ActualCount} ranked maps for guild {GuildId}",
                        rankedMapIdsToRemove.Count, affectedRows, guildId);
                else if (logger.IsEnabled(LogLevel.Information))
                    logger.LogInformation("Deleted {DeletedCount} ranked maps for guild {GuildId}", affectedRows,
                        guildId);
            }
            else if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("No ranked maps to remove for guild {GuildId}", guildId);
            }
        }
        finally
        {
            foreach (var affected in affectedContexts)
                await RefreshMemberStatsAsync(affected, token);
        }

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed legacy GuildSaber map import for guild {GuildId}", guildId);
    }

    private Task<(int RemovedCount, ContextId? TargetId)> RemoveUnseenRankingsAsync(
        ContextId contextId, HashSet<RankedMapId> mapIds, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync((dbContext, contextId, mapIds),
            static async (state, token) =>
            {
                var db = state.dbContext;
                await using var transaction =
                    await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
                var sync = await ContextSyncService.GetForWriteAsync(db, state.contextId, token);
                if (sync?.TargetContextId == state.contextId)
                    return (0, (ContextId?)null);

                // Recheck legacy ownership and bindings after enumerating the remote catalog.
                var source = db.RankedMaps.Where(x => x.ContextId == state.contextId && state.mapIds.Contains(x.Id)
                    && x.Thread.IsLegacyImport && !x.Categories.Any(category => category.LegacyCategoryId == null));
                var targetId = sync?.TargetContextId;
                var copies = db.RankedMaps.Where(x => x.ContextId == targetId
                                                      && source.Any(map => map.ThreadId == x.Thread.SourceThreadId));
                var ids = source.Select(x => x.Id);
                if (targetId.HasValue)
                    ids = ids.Concat(copies.Select(x => x.Id));

                await RankedScoreUpdateRankPipeline.LockMapsAsync(await ids.ToArrayAsync(token), db, token);
                if (targetId.HasValue)
                    await copies.ExecuteDeleteAsync(token);
                var removed = await source.ExecuteDeleteAsync(token);
                await transaction.CommitAsync(token);
                return (removed, targetId);
            }, token);

    private async Task RefreshMemberStatsAsync(ContextId contextId, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();

        var context = await dbContext.Contexts
            .Include(x => x.Points)
            .SingleOrDefaultAsync(x => x.Id == contextId, token);

        if (context is null)
            return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Recalculating member stats for context {ContextId}", contextId);
        await memberStatsPipeline.ExecuteAsync(context,
            dbContext.ContextMembers.Where(x => x.ContextId == contextId).Select(x => x.PlayerId), token: token);
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed recalculating member stats for context {ContextId}", contextId);
    }

    private static RankedMapRequests.RankedMapRequirements MapRequirements(RankedDifficultyData difficulty)
        => new(
            NeedConfirmation: difficulty.Requirements.HasFlag(ERequirements.NeedAdminConfirmation),
            NeedFullCombo: difficulty.Requirements.HasFlag(ERequirements.FullCombo),
            MaxPauseDurationSec: difficulty.Requirements.HasFlag(ERequirements.MaxPauses) ? 2f : null,
            ProhibitedModifiers: ModifiersMapper.ToModifiers(difficulty.ProhibitedModifiers).Map(),
            MandatoryModifiers: ModifiersMapper.ToModifiers(difficulty.MandatoryModifiers).Map(),
            MinAccuracy: difficulty.MinScoreRequirement == 0
                ? null
                : (int)((float)difficulty.MinScoreRequirement / difficulty.MaxScore * 100f));

    private static Expression<Func<SongDifficulty, bool>> MatchesLegacyDifficulty(
        BeatSaverKey key, MapVersionInput primary)
        => version => version.Difficulty == primary.Difficulty
                      && version.GameMode.Name == primary.Characteristic
                      && version.Song.BeatSaverKey != null
                      && EF.Functions.ILike(version.Song.BeatSaverKey, key);

    private Task<bool> WasUnrankedAsync(
        ContextId contextId, Expression<Func<SongDifficulty, bool>> matches, CancellationToken token)
        => dbContext.MapRequestThreads.Where(x => x.ContextId == contextId && x.IsLegacyImport && x.RankedMap == null)
            .AnyAsync(thread => thread.Proposals.OfType<AcceptedProposal>()
                .OrderByDescending(x => x.AcceptedAt).ThenByDescending(x => x.Id)
                .Select(x => x.Change is MapProposalChange.Unrank
                             && ((MapProposalChange.Rank)((MapProposalChange.Unrank)x.Change).TargetAcceptedProposal
                                 .Change)
                             .MapVersions.Any(version => matches.Invoke(version.SongDifficulty)))
                .FirstOrDefault(), token);

    private async Task<(MapRequestThreadId? ThreadId, MapProposalId? ProposalId)> GetPendingImportAsync(
        ContextId contextId, MapRequestThreadId? threadId, LegacyImport import, CancellationToken token)
    {
        var request = import.Request;
        var primary = request.MapVersions.Single();
        var matches = MatchesLegacyDifficulty(import.Key, primary);

        var pending = await dbContext.MapProposals
            .Where(x => x.Thread.ContextId == contextId && x.Thread.IsLegacyImport && x.AuthorId == null)
            .Where(x => x is DraftProposal || x is SubmittedProposal)
            .Where(x => threadId == null ? x.Thread.RankedMap == null : x.ThreadId == threadId)
            .Where(x => x.Change is MapProposalChange.Rank)
            .Select(x => new { x.Id, x.ThreadId, Rank = (MapProposalChange.Rank)x.Change })
            .Where(x => x.Rank.MapVersions.Any(v => matches.Invoke(v.SongDifficulty)))
            .OrderByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id, x.ThreadId, x.Rank.Requirements, x.Rank.Rating,
                Categories = x.Rank.Categories.Select(c => c.CategoryId).ToArray(),
                Achievements = x.Rank.Achievements.Select(a => a.AchievementId).ToArray(),
                Versions = x.Rank.MapVersions
                    .OrderBy(v => v.Order).ThenBy(v => v.SongDifficultyId).ThenBy(v => v.PlayModeId)
                    .Select(v => new
                    {
                        Matches = matches.Invoke(v.SongDifficulty),
                        v.SongDifficulty.Song.Hash,
                        Version = new RetainedVersion(v.SongDifficultyId, v.PlayModeId, v.PlayModeName, v.Order)
                    }).ToArray()
            })
            .FirstOrDefaultAsync(token);

        if (pending is null) return (threadId, null);

        // Only retry the latest proposal if it still describes the entire ranking.
        var first = pending.Versions[0];
        var retained = pending.Versions.Skip(import.HasRetainedPrimary ? 0 : 1).Select(x => x.Version);
        var sameVersions = first.Matches
                           && primary.Song is SongReference.ByHash(var hash)
                           && string.Equals(first.Hash, hash, StringComparison.OrdinalIgnoreCase)
                           && first.Version.PlayModeName == primary.PlayMode && first.Version.Order == primary.Order
                           && retained.SequenceEqual(import.Retained);

        var canRetry = sameVersions
                       && pending.Requirements.Map() == request.Requirements
                       && pending.Rating.DiffStar?.Value == request.Rating.DifficultyStar
                       && pending.Rating.AccStar?.Value == request.Rating.AccuracyStar
                       && pending.Categories.ToHashSet().SetEquals(request.CategoryIds)
                       && pending.Achievements.ToHashSet().SetEquals(request.AchievementIds);

        return (pending.ThreadId, canRetry ? pending.Id : null);
    }

    private async Task<RetainedVersion[]> GetRetainedVersionsAsync(
        RankedMapId rankedMapId, Expression<Func<MapVersion, bool>> isPrimary, CancellationToken token)
    {
        var versions = await dbContext.MapVersions
            .Where(x => x.RankedMapId == rankedMapId)
            .OrderByDescending(isPrimary).ThenBy(x => x.Order)
            .ThenBy(x => x.SongDifficultyId).ThenBy(x => x.PlayModeId)
            .Select(x => new
            {
                x.SongDifficultyId, x.PlayModeId, IsPrimary = isPrimary.Invoke(x),
                PlayMode = dbContext.PlayModes.Where(mode => mode.Id == x.PlayModeId).Select(mode => mode.Name).First()
            })
            .ToArrayAsync(token);

        // Reserve order zero for a new leaderboard unless we are promoting an existing version.
        var offset = versions is [{ IsPrimary: true }, ..] ? 0 : 1;
        return versions.Select((version, order) => new RetainedVersion(
                version.SongDifficultyId, version.PlayModeId, version.PlayMode,
                (byte)Math.Min(order + offset, byte.MaxValue)))
            .ToArray();
    }

    private async Task ImportProposalAsync(
        ContextId contextId, MapRequestThreadId? currentThreadId, LegacyImport import, bool fetchLeaderboardScores,
        HashSet<ContextId> affectedContexts, CancellationToken token)
    {
        var (threadId, proposalId) = await GetPendingImportAsync(contextId, currentThreadId, import, token);

        if (proposalId is null)
        {
            var creation = await draftService.CreateImportedAsync(contextId, threadId, import, token);
            for (var retry = 0; retry < 2 && creation is CreateResponse.RateLimited limited; retry++)
            {
                await Task.Delay(limited.RetryAfter, token);
                creation = await draftService.CreateImportedAsync(contextId, threadId, import, token);
            }

            if (creation is not CreateResponse.Success(var draft))
            {
                logger.LogWarning(
                    "Legacy proposal creation failed for map {BeatSaverKey} in context {ContextId}: {Result}",
                    import.Key, contextId, creation);
                return;
            }

            proposalId = draft.Id;
        }

        if (await dbContext.MapProposals.OfType<DraftProposal>().AnyAsync(x => x.Id == proposalId, token))
        {
            var submission = await proposalService.SubmitImportedAsync(contextId, proposalId.Value, token);
            if (submission is not MapProposalService.TransitionResponse.Success)
            {
                logger.LogWarning("Legacy proposal submission failed: {Result}", submission);
                await dbContext.MapProposals
                    .OfType<DraftProposal>()
                    .Where(x => x.Id == proposalId && x.AuthorId == null)
                    .ExecuteDeleteAsync(token);

                dbContext.ChangeTracker.Clear();
                return;
            }
        }

        var review = await reviewService.AcceptImportedAsync(contextId, proposalId.Value, token);
        if (review is not MapProposalReviewService.ReviewResponse.Accepted accepted)
        {
            logger.LogWarning("Legacy proposal {ProposalId} remains submitted for review: {Result}", proposalId,
                review);
            return;
        }

        if (accepted.TargetContextId is { } targetContextId)
            affectedContexts.Add(targetContextId);

        await applyPipeline.ExecuteAsync(accepted.RankedMapId, accepted.AddedDifficultyIds,
            fetchLeaderboardScores: fetchLeaderboardScores, refreshMemberStats: false,
            removedDifficulties: accepted.RemovedDifficulties, token: token);

        if (accepted.TargetRankedMapId is { } targetId)
            await applyPipeline.ExecuteAsync(targetId, [], fetchLeaderboardScores: false, refreshMemberStats: false,
                removedDifficulties: accepted.RemovedDifficulties, token: token);
    }

    internal async Task<(Dictionary<LegacyCategoryId, Category> Categories, Dictionary<LegacyLevelId, DifficultyStar>
            Ratings)?>
        SyncLegacyDefinitionsAsync(GuildId guildId, ContextId contextId, CancellationToken token)
    {
        if (!(await legacyGuildSaberApi.GetRankingCategoriesAsync(guildId, token)).TryGetValue(out var legacyCategories,
                out var error))
        {
            logger.LogWarning("Legacy category import failed for guild {GuildId}: {Error}", guildId, error);
            return null;
        }

        if (!(await legacyGuildSaberApi.GetRankingLevelsAsync(guildId, token: token)).TryGetValue(out var legacyLevels,
                out error))
        {
            logger.LogWarning("Legacy level import failed for guild {GuildId}: {Error}", guildId, error);
            return null;
        }

        if (legacyCategories.Any(x => x.GuildId != guildId.Value) || legacyLevels.Any(x => x.GuildId != guildId.Value))
        {
            logger.LogWarning("Legacy ranking definitions for guild {GuildId} contain entries from another guild.",
                guildId);
            return null;
        }

        if (legacyLevels.FirstOrDefault(x => GetLegacyExclusiveMaxStar(x.LevelNumber) <= x.LevelNumber) is { } invalid)
        {
            logger.LogWarning(
                "Legacy level {LegacyLevelId} has no representable upper star bound in context {ContextId}",
                invalid.Id, contextId);
            return null;
        }

        var categories = await achievementService.WithCategoryLockAsync(contextId,
            (pipeline: this, dbContext, guildId, contextId, legacyCategories, legacyLevels),
            static async (state, token) =>
            {
                var sync = await ContextSyncService.GetForWriteAsync(state.dbContext, state.contextId, token);
                if (sync?.TargetContextId == state.contextId)
                    return null;

                var categories = await state.pipeline.SyncContextCategoriesUnderLockAsync(
                    state.guildId, state.contextId, state.legacyCategories, token);
                if (categories is null)
                    return null;

                await state.pipeline.SyncAchievementDefinitionsAsync(state.contextId, categories,
                    state.legacyLevels, token);
                if (sync is not null)
                    await CategoryService.SyncAsync(state.dbContext, sync.TargetContextId, categories.Values, token);
                return categories;
            }, token);
        dbContext.ChangeTracker.Clear();
        return categories is null ? null : (categories, legacyLevels.ToDictionary(x => x.Id, x => x.LevelNumber));
    }

    private async Task<Dictionary<LegacyCategoryId, Category>?> SyncContextCategoriesUnderLockAsync(
        GuildId guildId, ContextId contextId, RankingCategory[] legacyCategories,
        CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        var local = await dbContext.Categories.AsTracking().Where(x => x.ContextId == contextId).ToArrayAsync(token);
        var imported = local.Where(x => x.LegacyCategoryId.HasValue)
            .ToDictionary(x => x.LegacyCategoryId!.Value);
        var unboundByName = local.Where(x => x.LegacyCategoryId is null)
            .ToLookup(x => x.Info.Name, StringComparer.Ordinal);
        var legacyByName = legacyCategories.ToLookup(x => x.Name?.Trim(), StringComparer.Ordinal);
        var synced = new Dictionary<LegacyCategoryId, Category>(legacyCategories.Length);

        foreach (var oldCategory in legacyCategories)
        {
            // Legacy categories may use an empty description.
            var description = oldCategory.Description is { } text && string.IsNullOrWhiteSpace(text)
                ? Success(Description.CreateUnsafe(string.Empty).Value)
                : Description.TryCreate(oldCategory.Description);
            if (!(from name in Name_2_50.TryCreate(oldCategory.Name)
                  from details in description
                  select new CategoryInfo(name, details)).TryGetValue(out var info, out var error))
            {
                logger.LogWarning("Invalid legacy category {LegacyCategoryId} in context {ContextId}: {Error}",
                    oldCategory.Id, contextId, error);
                return null;
            }

            if (!imported.TryGetValue(oldCategory.Id, out var category))
            {
                var matches = unboundByName[info.Name];
                if (matches.Count() == 1 && legacyByName[info.Name].Count() == 1)
                {
                    category = matches.Single();
                }
                else
                {
                    category = new Category { ContextId = contextId, GuildId = guildId };
                    dbContext.Categories.Add(category);
                }

                category.LegacyCategoryId = oldCategory.Id;
            }

            category.Info = info;
            synced.Add(oldCategory.Id, category);
        }

        return synced;
    }

    private async Task SyncAchievementDefinitionsAsync(
        ContextId contextId, Dictionary<LegacyCategoryId, Category> categories, RankingLevel[] legacyLevels,
        CancellationToken token)
    {
        var achievements = await dbContext.Achievements.OfType<DiffStarAchievement>().AsTracking().AsSplitQuery()
            .Where(x => x.ContextId == contextId && x.LegacyLevelId != null)
            .Include(x => x.PrerequisiteGroups.Where(group => group.IsLegacyImport)).ThenInclude(x => x.Prerequisites)
            .ToDictionaryAsync(x => new LegacyAchievementKey(x.LegacyLevelId!.Value, x.LegacyCategoryId!.Value), token);
        var lines = await dbContext.AchievementLines.AsTracking().Where(x => x.ContextId == contextId)
            .Include(x => x.Checkpoints).Where(x => x.LegacyCategoryId != null)
            .ToDictionaryAsync(x => x.LegacyCategoryId!.Value, token);
        var importedProgressions = await dbContext.LegacyAchievementLineImports.Where(x => x.ContextId == contextId)
            .Select(x => x.LegacyCategoryId).ToHashSetAsync(token);
        var seedProfile = importedProgressions.Count == 0
                          && !await dbContext.AchievementLines.AnyAsync(x => x.ContextId == contextId, token)
                          && !await dbContext.ContextProfileItems.AnyAsync(x => x.ContextId == contextId, token);
        var result = new Dictionary<LegacyAchievementKey, DiffStarAchievement>();
        var orderedLevels = legacyLevels.OrderBy(x => x.LevelNumber.Value).ThenBy(x => x.Id.Id).ToArray();
        var checkpoints = new Dictionary<LegacyCategoryId, List<DiffStarAchievement>>();

        foreach (var (legacyCategoryId, category) in categories.Select(x => (x.Key, (Category?)x.Value))
                     .Prepend((new LegacyCategoryId(0), null)))
        {
            var ordered = new List<DiffStarAchievement>();
            foreach (var legacyLevel in orderedLevels)
            {
                var info = new AchievementInfo($"Lvl {legacyLevel.LevelNumber.Value:G}",
                    Color.FromArgb(legacyLevel.Color));
                var bindings = new AchievementDiscordBindings(DiscordRoleId.TryCreate(legacyLevel.DiscordRoleId)
                    .Match(roleId => (DiscordRoleId?)roleId, _ => null));
                var minStar = legacyLevel.LevelNumber;
                var maxStar = GetLegacyExclusiveMaxStar(legacyLevel.LevelNumber);
                var key = new LegacyAchievementKey(legacyLevel.Id, legacyCategoryId);
                if (!achievements.TryGetValue(key, out var achievement))
                {
                    achievement = new DiffStarAchievement(default, contextId, info, bindings, default, minStar, 1,
                        maxStar)
                    {
                        LegacyLevelId = legacyLevel.Id,
                        LegacyCategoryId = legacyCategoryId,
                        SyncLegacyPrerequisite = true,
                        SyncLegacyDefinition = true
                    };
                    if (category is not null)
                    {
                        achievement.CategoryMatch = MapPoolCategoryMatch.AnySelected;
                        achievement.PoolCategories.Add(category);
                    }

                    dbContext.Achievements.Add(achievement);
                }

                else if (achievement.SyncLegacyDefinition)
                {
                    achievement.Info = info;
                    achievement.DiscordBindings = bindings;
                    achievement.MinStar = minStar;
                    achievement.MaxStar = maxStar;
                }

                result.Add(key, achievement);
                if (GetLegacyProgressionOrder(legacyLevel.LevelNumber) is not null)
                    ordered.Add(achievement);
            }

            if (ordered.Count == 0)
                continue;

            checkpoints.Add(legacyCategoryId, ordered);
            if (!importedProgressions.Add(legacyCategoryId) || lines.ContainsKey(legacyCategoryId))
                continue;

            var line = new AchievementLine
            {
                ContextId = contextId,
                Name = category is null ? "Main" : category.Info.Name,
                LegacyCategoryId = legacyCategoryId,
                SyncLegacyCheckpoints = true
            };
            lines.Add(legacyCategoryId, line);
            dbContext.AchievementLines.Add(line);
            dbContext.LegacyAchievementLineImports.Add(new LegacyAchievementLineImport
                { ContextId = contextId, LegacyCategoryId = legacyCategoryId });
        }

        await dbContext.SaveChangesAsync(token);

        var predecessors = new Dictionary<AchievementId, AchievementId>();
        foreach (var ordered in checkpoints.Values)
            for (var position = 1; position < ordered.Count; position++)
                predecessors.Add(ordered[position].Id, ordered[position - 1].Id);

        var profilePosition = 0;
        foreach (var (legacyCategoryId, line) in lines)
        {
            var ordered = checkpoints.GetValueOrDefault(legacyCategoryId) ?? [];
            if (line.SyncLegacyCheckpoints)
            {
                if (categories.TryGetValue(legacyCategoryId, out var category))
                    line.Name = category.Info.Name;
                AchievementLineService.SetCheckpoints(dbContext, line, [.. ordered.Select(x => x.Id)]);
            }

            if (!seedProfile)
                continue;

            if (legacyCategoryId == new LegacyCategoryId(0))
                dbContext.ContextMainAchievementLines.Add(new ContextMainAchievementLine
                    { ContextId = contextId, LineId = line.Id });
            else
                dbContext.ContextProfileItems.Add(new ContextProfileItem
                {
                    ContextId = contextId, Position = profilePosition++, LineId = line.Id
                });
        }

        foreach (var achievement in achievements.Values.Concat(result.Values).Distinct()
                     .Where(x => x.SyncLegacyPrerequisite))
        {
            var group = achievement.PrerequisiteGroups.SingleOrDefault(x => x.IsLegacyImport);
            var hasPredecessor = predecessors.TryGetValue(achievement.Id, out var predecessor);
            if (group is not null && hasPredecessor &&
                group.Prerequisites.Single().RequiredAchievementId == predecessor)
                continue;
            if (group is not null)
                dbContext.AchievementPrerequisiteGroups.Remove(group);
            if (hasPredecessor)
                achievement.PrerequisiteGroups.Add(new AchievementPrerequisiteGroup
                {
                    ContextId = contextId, AchievementId = achievement.Id, RequiredCount = 1, IsLegacyImport = true,
                    Prerequisites =
                        [new AchievementPrerequisite { ContextId = contextId, RequiredAchievementId = predecessor }]
                });
        }

        await dbContext.SaveChangesAsync(token);
    }

    internal static DifficultyStar GetLegacyExclusiveMaxStar(float minStar)
        => DifficultyStar.CreateUnsafe(MathF.Floor(minStar) + 1);

    internal static uint? GetLegacyProgressionOrder(float legacyLevelNumber)
        => legacyLevelNumber.Equals(100f) ? null : (uint)Math.Round(legacyLevelNumber);
}