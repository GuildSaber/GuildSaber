using System.Data;
using System.Runtime.CompilerServices;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.MapRequests.Settings;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.MapRequests.Votes;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GuildSaber.Api.Features.MapRequests.Services;

public sealed class MapProposalReviewService(
    ServerDbContext dbContext,
    MapProposalService proposalService,
    RankedMapLimitService rankedMapService,
    TimeProvider timeProvider,
    IOptions<MapProposalReviewSettings> settings,
    IBackgroundTaskQueue taskQueue,
    IServiceScopeFactory scopeFactory)
{
    private static readonly string _reviewProposalFormattableString =
        $$"""
          UPDATE "{{nameof(ServerDbContext.MapProposals)}}"
          SET "status" = {0},
              "{{nameof(AcceptedProposal.AcceptedAt)}}" = CASE WHEN {0} = {{(byte)MapProposalStatus.Accepted}} THEN {1} ELSE NULL END,
              "{{nameof(AcceptedProposal.AcceptedById)}}" = CASE WHEN {0} = {{(byte)MapProposalStatus.Accepted}} THEN {2}::integer ELSE NULL END,
              "{{nameof(ClosedProposal.ClosedAt)}}" = CASE WHEN {0} = {{(byte)MapProposalStatus.Closed}} THEN {1} ELSE NULL END,
              "{{nameof(ClosedProposal.ClosedById)}}" = CASE WHEN {0} = {{(byte)MapProposalStatus.Closed}} THEN {2}::integer ELSE NULL END,
              "{{nameof(ClosedProposal.Reason)}}" = {3}
          WHERE "{{nameof(MapProposal.Id)}}" = {4}
              AND "{{nameof(MapProposal.ThreadId)}}" = {5}
              AND "status" = {{(byte)MapProposalStatus.Submitted}}
          """;

    private static readonly string _closeAlternativesFormattableString =
        $$"""
          UPDATE "{{nameof(ServerDbContext.MapProposals)}}"
          SET "status" = {{(byte)MapProposalStatus.Closed}},
              "{{nameof(ClosedProposal.ClosedAt)}}" = {0},
              "{{nameof(ClosedProposal.ClosedById)}}" = {1},
              "{{nameof(ClosedProposal.Reason)}}" = {2}
          WHERE "{{nameof(MapProposal.ThreadId)}}" IN ({3}, {4}::bigint)
              AND "status" = {{(byte)MapProposalStatus.Submitted}}
          """;

    public closed record ReviewResponse
    {
        public sealed record Accepted(
            AcceptedProposal Proposal,
            RankedMapId RankedMapId,
            SongDifficultyId[] AddedDifficultyIds) : ReviewResponse
        {
            public RankedMapId? TargetRankedMapId { get; init; }
            public ContextId? TargetContextId { get; init; }
            public bool RemovedDifficulties { get; init; }
        }

        public sealed record Unranked(
            AcceptedProposal Proposal,
            RankedMapId RemovedRankedMapId,
            ContextId ContextId) : ReviewResponse
        {
            public ContextId? TargetContextId { get; init; }
        }

        public sealed record TargetChanged : ReviewResponse;

        public sealed record Denied(ClosedProposal Proposal) : ReviewResponse;

        public sealed record NotFound : ReviewResponse;

        public sealed record InvalidState : ReviewResponse;

        public sealed record Conflict : ReviewResponse;

        public sealed record SyncTarget : ReviewResponse;

        public sealed record VoteRequirementsNotMet(
            int PositiveVotes,
            int NegativeVotes,
            int RequiredPositiveVotes,
            bool RequireNoNegativeVotes) : ReviewResponse;

        public sealed record TooManyRankedMaps(int CurrentCount, int MaximumCount) : ReviewResponse;

        public sealed record ValidationFailure(IEnumerable<KeyValuePair<string, string[]>> Errors) : ReviewResponse;
    }

    public async Task<ReviewResponse> AcceptAsync(
        ContextId contextId, MapProposalId proposalId, PlayerId playerId, bool bypassVoteRequirements = false,
        CancellationToken token = default)
    {
        var response = await ReviewAsync(contextId, proposalId, playerId, MapProposalStatus.Accepted, null,
            bypassVoteRequirements, token);
        if (response is ReviewResponse.Accepted accepted)
            await taskQueue.QueueBackgroundWorkItemAsync(async cancellationToken =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var pipeline = scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>();
                await pipeline.ExecuteAsync(accepted.RankedMapId, accepted.AddedDifficultyIds,
                    removedDifficulties: accepted.RemovedDifficulties, token: cancellationToken);
                if (accepted.TargetRankedMapId is { } targetId)
                    await pipeline.ExecuteAsync(targetId, [], fetchLeaderboardScores: false,
                        removedDifficulties: accepted.RemovedDifficulties, token: cancellationToken);
            });
        if (response is ReviewResponse.Unranked unranked)
            await taskQueue.QueueBackgroundWorkItemAsync(async cancellationToken =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var pipeline = scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>();
                await pipeline.ExecuteUnrankingAsync(unranked.ContextId, cancellationToken);
                if (unranked.TargetContextId is { } targetId)
                    await pipeline.ExecuteUnrankingAsync(targetId, cancellationToken);
            });
        return response;
    }

    public Task<ReviewResponse> DenyAsync(
        ContextId contextId, MapProposalId proposalId, PlayerId playerId, string? reason, CancellationToken token)
        => ReviewAsync(contextId, proposalId, playerId, MapProposalStatus.Closed, reason, token: token);

    // Trusted import applies refreshes inline. Enqueuing from the import worker could fill its own bounded queue.
    internal Task<ReviewResponse> AcceptImportedAsync(
        ContextId contextId, MapProposalId proposalId, CancellationToken token)
        => ReviewAsync(contextId, proposalId, null, MapProposalStatus.Accepted, null, bypassVoteRequirements: true,
            token: token);

    private Task<ReviewResponse> ReviewAsync(
        ContextId contextId, MapProposalId proposalId, PlayerId? playerId, MapProposalStatus status, string? reason,
        bool bypassVoteRequirements = false, CancellationToken token = default)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (service: this, contextId, proposalId, playerId, status, reason, bypassVoteRequirements),
            static (state, cancellationToken) => state.service.ReviewCoreAsync(
                state.contextId, state.proposalId, state.playerId, state.status, state.reason,
                state.bypassVoteRequirements, cancellationToken),
            token);

    private async Task<ReviewResponse> ReviewCoreAsync(
        ContextId contextId, MapProposalId proposalId, PlayerId? playerId, MapProposalStatus status, string? reason,
        bool bypassVoteRequirements, CancellationToken token)
    {
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Save or discard pending changes before reviewing a proposal.");

        // Load a fresh writable graph. The operation owns its tracked changes, including rollback cleanup.
        dbContext.ChangeTracker.Clear();
        try
        {
            await using var transaction = await dbContext.Database
                .BeginTransactionAsync(IsolationLevel.Serializable, token);
            var proposal = await GetProposal(contextId, proposalId).SingleOrDefaultAsync(token);
            if (proposal is null)
                return new ReviewResponse.NotFound();

            var guildId = await dbContext.Contexts.Where(x => x.Id == contextId).Select(x => x.GuildId)
                .SingleAsync(token);
            if (proposal is not SubmittedProposal submitted
                || playerId is null && (proposal.AuthorId is not null || !await dbContext.MapRequestThreads
                    .AnyAsync(x => x.Id == proposal.ThreadId && x.IsLegacyImport, token)))
                return new ReviewResponse.InvalidState();

            var now = timeProvider.GetUtcNow();
            RankedMap? map = null;
            RankedMap? targetMap = null;
            MapRequestThreadId? targetThreadId = null;
            SongDifficultyId[] addedDifficulties = [];
            var removedDifficulties = false;
            if (status == MapProposalStatus.Accepted)
            {
                var sync = await ContextSyncService.GetForWriteAsync(dbContext, contextId, token);
                if (sync?.TargetContextId == contextId)
                    return new ReviewResponse.SyncTarget();

                if (!bypassVoteRequirements)
                {
                    var votes = await dbContext.MapProposalVotes.OfType<RankingTeamProposalVote>()
                        .Where(x => x.ProposalId == proposalId)
                        .GroupBy(x => x.ProposalId)
                        .Select(x => new
                        {
                            Positive = x.Count(vote => vote.IsPositive),
                            Negative = x.Count(vote => !vote.IsPositive)
                        })
                        .SingleOrDefaultAsync(token);
                    if ((votes?.Positive ?? 0) < settings.Value.MinimumPositiveVotes
                        || settings.Value.RequireNoNegativeVotes && votes?.Negative > 0)
                        return new ReviewResponse.VoteRequirementsNotMet(votes?.Positive ?? 0, votes?.Negative ?? 0,
                            settings.Value.MinimumPositiveVotes, settings.Value.RequireNoNegativeVotes);
                }

                if (submitted.Change is MapProposalChange.Unrank unrank
                    && !await proposalService.IsUnrankingTargetCurrentAsync(
                        submitted.ThreadId, unrank.TargetAcceptedProposalId, token))
                    return new ReviewResponse.TargetChanged();

                var errors = await proposalService.ValidateAsync(contextId, submitted, token);
                if (submitted.Change is MapProposalChange.Rank { Rating: { AccStar: null } or { DiffStar: null } })
                    errors.Add(new KeyValuePair<string, string[]>(nameof(MapProposalChange.Rank.Rating),
                        ["Ratings must be resolved before acceptance."]));
                if (errors.Count > 0)
                    return new ReviewResponse.ValidationFailure(errors);

                var targetContextId = sync?.TargetContextId;
                var targetThread = targetContextId.HasValue
                    ? await dbContext.MapRequestThreads.AsTracking()
                        .SingleOrDefaultAsync(x => x.ContextId == targetContextId
                                                   && x.SourceThreadId == proposal.ThreadId, token)
                    : null;
                targetThreadId = targetThread?.Id;
                (map, targetMap) = await LoadRankingsForUpdateAsync(submitted, targetThreadId, token);

                if (map is not null && (map.ContextId != contextId || map.GuildId != guildId)
                    || targetMap is not null
                    && (targetMap.ContextId != targetContextId || targetMap.GuildId != guildId))
                    return new ReviewResponse.ValidationFailure([
                        new KeyValuePair<string, string[]>(nameof(MapRequestThread.ContextId),
                            ["The ranked map and thread must belong to the same context."])
                    ]);

                if (targetContextId.HasValue && map is null != targetMap is null)
                    return new ReviewResponse.Conflict();

                var latestAcceptance = await dbContext.MapProposals.OfType<AcceptedProposal>()
                    .Where(x => x.ThreadId == proposal.ThreadId || x.ThreadId == targetThreadId)
                    .Select(x => (DateTimeOffset?)x.AcceptedAt)
                    .MaxAsync(token);
                // PostgreSQL timestamps have microsecond precision. Accepted changes need an unambiguous order.
                if (latestAcceptance is { } previous && now < previous.AddMicroseconds(1))
                    now = previous.AddMicroseconds(1);

                switch (submitted.Change)
                {
                    case MapProposalChange.Rank rank:
                        // Another revision may have added versions while the import resolved its new hash.
                        if (playerId is null && map is not null)
                        {
                            var proposed = rank.MapVersions.Select(x => (x.SongDifficultyId, x.PlayModeId)).ToHashSet();
                            if (map.MapVersions.Concat(targetMap?.MapVersions ?? [])
                                .Any(x => !proposed.Contains((x.SongDifficultyId, x.PlayModeId))))
                                return new ReviewResponse.TargetChanged();
                        }

                        if (map is null && rankedMapService.ValidateRankedMapCreationLimit(
                                await rankedMapService.GetCurrentGuildRankedMapCount(guildId, token),
                                await rankedMapService.GetBoostsCountsAsync(guildId, token),
                                countToAdd: targetContextId.HasValue ? 2 : 1).TryGetError(out var limit))
                            return new ReviewResponse.TooManyRankedMaps(limit.current, limit.max);

                        var previousDifficulties = map?.MapVersions.Select(x => x.SongDifficultyId)
                            .Distinct().ToArray() ?? [];
                        map = await ApplyAsync(map, guildId, contextId, submitted.ThreadId, rank, now, null, token);
                        if (targetContextId.HasValue)
                        {
                            targetThread ??= new MapRequestThread
                            {
                                ContextId = targetContextId.Value, SourceThreadId = proposal.ThreadId, CreatedAt = now
                            };
                            targetMap = await ApplyAsync(targetMap, guildId, targetThread.ContextId, targetThread.Id,
                                rank, now, targetThread, token);
                            if (targetMap.Categories.Count != map.Categories.Count)
                                return new ReviewResponse.Conflict();

                            RecordSync(targetThread, contextId, playerId, now, Snapshot(targetMap, rank));
                        }

                        var difficulties = rank.MapVersions.Select(x => x.SongDifficultyId).ToHashSet();
                        addedDifficulties = [.. difficulties.Except(previousDifficulties)];
                        removedDifficulties = previousDifficulties.Any(id => !difficulties.Contains(id));
                        break;
                    case MapProposalChange.Unrank removal:
                        if (map is null) return new ReviewResponse.TargetChanged();
                        dbContext.RankedMaps.Remove(map);
                        if (targetMap is not null && targetThread is not null)
                        {
                            var acceptedId = await dbContext.MapProposals.OfType<AcceptedProposal>()
                                .Where(x => x.ThreadId == targetMap.ThreadId)
                                .OrderByDescending(x => x.AcceptedAt).ThenByDescending(x => x.Id)
                                .Select(x => (MapProposalId?)x.Id).FirstOrDefaultAsync(token);
                            if (acceptedId is null) return new ReviewResponse.Conflict();

                            RecordSync(targetThread, contextId, playerId, now, new MapProposalChange.Unrank
                            {
                                TargetAcceptedProposalId = acceptedId.Value, Reason = removal.Reason
                            });
                            dbContext.RankedMaps.Remove(targetMap);
                        }

                        break;
                }
            }

            if (await dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                    _reviewProposalFormattableString, (byte)status, now, playerId?.Value!, reason!, proposalId.Value,
                    proposal.ThreadId.Value), token) == 0)
                return new ReviewResponse.Conflict();

            if (status == MapProposalStatus.Accepted)
                await dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                    _closeAlternativesFormattableString, now, playerId?.Value!, "Another proposal was accepted.",
                    proposal.ThreadId.Value, targetThreadId?.Value!), token);

            if (status == MapProposalStatus.Accepted || !await dbContext.MapProposals.OfType<SubmittedProposal>()
                    .AnyAsync(x => x.ThreadId == proposal.ThreadId, token))
                await dbContext.MapRequestThreadBoosts
                    .Where(x => x.ThreadId == proposal.ThreadId || x.ThreadId == targetThreadId)
                    .ExecuteDeleteAsync(token);

            await dbContext.SaveChangesAsync(token);
            if (removedDifficulties)
                await ApplyMapProposalPipeline.DeleteObsoleteScoresAsync(dbContext, map!.Id, targetMap?.Id, token);

            var updated = await GetProposal(contextId, proposalId).SingleAsync(token);
            await transaction.CommitAsync(token);
            return updated switch
            {
                AcceptedProposal accepted when submitted.Change is MapProposalChange.Unrank =>
                    new ReviewResponse.Unranked(accepted, map!.Id, contextId)
                        { TargetContextId = targetMap?.ContextId },
                AcceptedProposal accepted => new ReviewResponse.Accepted(accepted, map!.Id, addedDifficulties)
                {
                    TargetRankedMapId = targetMap?.Id, TargetContextId = targetMap?.ContextId,
                    RemovedDifficulties = removedDifficulties
                },
                ClosedProposal closed => new ReviewResponse.Denied(closed),
                _ => throw new InvalidOperationException(
                    "The proposal did not transition to the requested review state.")
            };
        }
        catch (Exception exception)
            when ((exception as PostgresException ??
                   exception.InnerException as PostgresException) is { SqlState: var sqlState }
                  && (sqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
                      || ExecutionStrategy.Current?.RetriesOnFailure is not true
                      && sqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected))
        {
            return new ReviewResponse.Conflict();
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    private IQueryable<MapProposal> GetProposal(ContextId contextId, MapProposalId proposalId)
        => dbContext.MapProposals.Where(x => x.Id == proposalId && x.Thread.ContextId == contextId)
            .Include(x => x.Change).ThenInclude(x => ((MapProposalChange.Rank)x).MapVersions)
            .Include(x => x.Change).ThenInclude(x => ((MapProposalChange.Rank)x).Categories)
            .Include(x => x.Change).ThenInclude(x => ((MapProposalChange.Rank)x).Achievements).AsSplitQuery();

    private async Task<(RankedMap? Source, RankedMap? Target)> LoadRankingsForUpdateAsync(
        SubmittedProposal proposal, MapRequestThreadId? targetThreadId, CancellationToken token)
    {
        var query = dbContext.RankedMaps.AsTracking()
            .Where(x => x.ThreadId == proposal.ThreadId || x.ThreadId == targetThreadId);
        var ids = await query.Select(x => x.Id).ToArrayAsync(token);
        if (ids.Length == 0)
            return (null, null);

        await RankedScoreUpdateRankPipeline.LockMapsAsync(ids, dbContext, token);
        var maps = proposal.Change is MapProposalChange.Rank
            ? await query.Include(x => x.MapVersions).Include(x => x.Categories)
                .Include(x => x.Achievements).AsSplitQuery().ToArrayAsync(token)
            : await query.ToArrayAsync(token);
        return (maps.SingleOrDefault(x => x.ThreadId == proposal.ThreadId),
            maps.SingleOrDefault(x => x.ThreadId == targetThreadId));
    }

    private void RecordSync(
        MapRequestThread thread, ContextId sourceId, PlayerId? playerId, DateTimeOffset now, MapProposalChange change)
        => dbContext.MapProposals.Add(new AcceptedProposal
        {
            Thread = thread, CreatedAt = now, SubmittedAt = now, AcceptedAt = now, AcceptedById = playerId,
            Comment = $"Synced from context {sourceId}.", Change = change
        });

    private static MapProposalChange.Rank Snapshot(RankedMap target, MapProposalChange.Rank source)
        => new()
        {
            Requirements = source.Requirements, Rating = source.Rating,
            MapVersions = source.MapVersions.Select(version => new MapProposalVersion
            {
                SongDifficultyId = version.SongDifficultyId, PlayModeId = version.PlayModeId,
                PlayModeName = version.PlayModeName, Order = version.Order
            }).ToList(),
            Categories = target.Categories.Select(category => new MapProposalCategory
            {
                CategoryId = category.Id, Name = category.Info.Name
            }).ToList(),
            Achievements = target.Achievements.Select(achievement => new MapProposalAchievement
            {
                AchievementId = achievement.Id, Name = achievement.Info.Name
            }).ToList()
        };

    private async Task<RankedMap> ApplyAsync(
        RankedMap? map, GuildId guildId, ContextId contextId, MapRequestThreadId threadId,
        MapProposalChange.Rank proposal, DateTimeOffset now, MapRequestThread? targetThread,
        CancellationToken token)
    {
        var difficultyIds = proposal.MapVersions.Select(x => x.SongDifficultyId).Distinct();
        var songs = await dbContext.SongDifficulties
            .Where(x => difficultyIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.SongId, token);

        if (map is null)
        {
            map = new RankedMap
            {
                GuildId = guildId,
                ContextId = contextId,
                ThreadId = threadId,
                Thread = targetThread!,
                Info = new RankedMapInfo(now, now),
                Requirements = proposal.Requirements,
                Rating = new RankedMapRating
                {
                    AccStar = proposal.Rating.AccStar!.Value,
                    DiffStar = proposal.Rating.DiffStar!.Value
                },
                MapVersions = [],
                Categories = [],
                Achievements = []
            };
            dbContext.RankedMaps.Add(map);
        }
        else
        {
            map.Info = map.Info with { EditedAt = now };
            map.Requirements = proposal.Requirements;
            map.Rating.AccStar = proposal.Rating.AccStar!.Value;
            map.Rating.DiffStar = proposal.Rating.DiffStar!.Value;
        }

        var proposedVersions = proposal.MapVersions.ToDictionary(x => (x.SongDifficultyId, x.PlayModeId));
        for (var index = map.MapVersions.Count - 1; index >= 0; index--)
        {
            var version = map.MapVersions[index];
            if (proposedVersions.Remove((version.SongDifficultyId, version.PlayModeId), out var replacement))
            {
                version.Order = replacement.Order; // Keep AddedAt for versions already present.
            }
            else
            {
                map.MapVersions.RemoveAt(index);
                dbContext.MapVersions.Remove(version);
            }
        }

        foreach (var version in proposedVersions.Values)
            map.MapVersions.Add(new MapVersion
            {
                SongDifficultyId = version.SongDifficultyId,
                SongId = songs[version.SongDifficultyId],
                PlayModeId = version.PlayModeId,
                Order = version.Order,
                AddedAt = now
            });

        map.Categories.Clear();
        var categoryIds = proposal.Categories.Select(x => x.CategoryId);
        var categories = dbContext.Categories.AsTracking().Where(x => x.ContextId == contextId);
        categories = targetThread is null
            ? categories.Where(x => categoryIds.Contains(x.Id))
            : categories.Where(x => x.SourceCategoryId != null && categoryIds.Contains(x.SourceCategoryId.Value));
        await foreach (var category in categories.AsAsyncEnumerable().WithCancellation(token))
            map.Categories.Add(category);

        // A synchronized revision keeps the target's own ranked-map-list memberships.
        if (targetThread is not null)
            return map;

        var achievementIds = proposal.Achievements.Select(x => x.AchievementId);
        map.Achievements.Clear();
        await foreach (var achievement in dbContext.Achievements.OfType<RankedMapListAchievement>().AsTracking()
                           .Where(x => achievementIds.Contains(x.Id))
                           .AsAsyncEnumerable()
                           .WithCancellation(token))
            map.Achievements.Add(achievement);

        return map;
    }
}