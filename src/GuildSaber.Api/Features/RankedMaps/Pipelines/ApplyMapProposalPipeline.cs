using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;
using ReviewResponse = GuildSaber.Api.Features.MapRequests.Services.MapProposalReviewService.ReviewResponse;

namespace GuildSaber.Api.Features.RankedMaps.Pipelines;

/// <summary>Refreshes scores and member stats after a proposal's database transaction has committed.</summary>
public sealed class ApplyMapProposalPipeline(
    ServerDbContext dbContext,
    AddRankedMapPipeline addRankedMapPipeline,
    EditRankedMapPipeline editRankedMapPipeline,
    MemberStatsPipeline memberStatsPipeline,
    IServiceScopeFactory scopeFactory)
{
    internal async Task ApplyAcceptedAsync(
        ReviewResponse.Accepted accepted, bool fetchLeaderboardScores, bool refreshMemberStats, CancellationToken token)
    {
        try
        {
            await ExecuteCoreAsync(accepted.RankedMapId, accepted.AddedDifficultyIds, fetchLeaderboardScores,
                refreshMemberStats, accepted.RemovedDifficulties, accepted.TargetContextId, token);
        }
        finally
        {
            // Both revisions committed together. A failed download must not leave the target unscored.
            if (!token.IsCancellationRequested && accepted.TargetRankedMapId is { } targetId)
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var target = scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>();

                await target.ExecuteAsync(targetId, [], fetchLeaderboardScores: false,
                    refreshMemberStats, accepted.RemovedDifficulties, token);
            }
        }
    }

    public Task ExecuteAsync(
        RankedMapId rankedMapId, SongDifficultyId[] addedDifficultyIds, bool fetchLeaderboardScores = true,
        bool refreshMemberStats = true, bool removedDifficulties = false, CancellationToken token = default)
        => ExecuteCoreAsync(rankedMapId, addedDifficultyIds, fetchLeaderboardScores, refreshMemberStats,
            removedDifficulties, null, token);

    private async Task ExecuteCoreAsync(
        RankedMapId rankedMapId, SongDifficultyId[] addedDifficultyIds, bool fetchLeaderboardScores,
        bool refreshMemberStats, bool removedDifficulties, ContextId? targetContextId, CancellationToken token)
    {
        var contextId = await dbContext.RankedMaps
            .Where(x => x.Id == rankedMapId)
            .Select(x => (ContextId?)x.ContextId)
            .SingleOrDefaultAsync(token);

        if (contextId is null)
            return;

        // A scorer may have committed while review waited for the map lock, after its serializable snapshot.
        // Recheck the current versions under the lock in case a later revision restored a difficulty.
        if (removedDifficulties)
            await dbContext.Database.CreateExecutionStrategy().ExecuteAsync((dbContext, rankedMapId),
                static async (state, token) =>
                {
                    await using var transaction = await state.dbContext.Database.BeginTransactionAsync(token);

                    await RankedScoreUpdateRankPipeline.LockMapsAsync([state.rankedMapId], state.dbContext, token);
                    await DeleteObsoleteScoresAsync(state.dbContext, state.rankedMapId, null, token);
                    await transaction.CommitAsync(token);
                }, token);

        var affected = new Dictionary<ContextId, HashSet<PlayerId>>();

        try
        {
            if (fetchLeaderboardScores)
                await ImportLeaderboardScoresAsync(rankedMapId, addedDifficultyIds, RecordMember, token);
        }
        finally
        {
            // The proposal is committed. Score stored plays even if a leaderboard import fails.
            if (!token.IsCancellationRequested)
            {
                await editRankedMapPipeline.ExecuteAsync(rankedMapId, false, token);

                if (refreshMemberStats)
                    await RefreshMembersAsync(contextId.Value, null, token);

                foreach (var (id, players) in affected)
                    await RefreshMembersAsync(id, players.ToArray(), token);
            }
        }

        token.ThrowIfCancellationRequested();

        void RecordMember(ContextId id, PlayerId playerId)
        {
            // The proposal or its enclosing legacy import already refreshes both sides of a sync.
            if (id == contextId || id == targetContextId) return;

            if (!affected.TryGetValue(id, out var players))
                affected[id] = players = [];

            players.Add(playerId);
        }
    }

    private async Task ImportLeaderboardScoresAsync(
        RankedMapId rankedMapId, SongDifficultyId[] addedDifficultyIds, Action<ContextId, PlayerId> recordMember,
        CancellationToken token)
    {
        // Another proposal may have been accepted while this work waited in the queue.
        var addedDifficulties = await dbContext.SongDifficulties
            .Where(x =>
                ((IEnumerable<SongDifficultyId>)addedDifficultyIds).Contains(x.Id)
                && dbContext.MapVersions.Any(version =>
                    version.RankedMapId == rankedMapId
                    && version.SongDifficultyId == x.Id))
            .ToArrayAsync(token);

        foreach (var difficulty in addedDifficulties)
            await addRankedMapPipeline.ExecuteAsync(difficulty, recordMember, token);
    }

    internal static Task<int> DeleteObsoleteScoresAsync(
        ServerDbContext db, RankedMapId mapId, RankedMapId? targetId, CancellationToken token)
        => db.RankedScores
            .Where(score =>
                (score.RankedMapId == mapId || score.RankedMapId == targetId)
                && !db.MapVersions.Any(version =>
                    version.RankedMapId == score.RankedMapId
                    && version.SongDifficultyId == score.SongDifficultyId))
            .ExecuteDeleteAsync(token);

    public Task ExecuteUnrankingAsync(ContextId contextId, CancellationToken token)
        => RefreshMembersAsync(contextId, null, token);

    private async Task RefreshMembersAsync(ContextId contextId, IEnumerable<PlayerId>? affected,
                                           CancellationToken token)
    {
        // A newly attached point may have finished its backfill while we were downloading leaderboard plays.
        var context = await dbContext.Contexts
            .Where(x => x.Id == contextId)
            .Select(MemberStatsContext.Project())
            .SingleOrDefaultAsync(token);

        if (context is null) return;

        // Removed versions and changed achievement/category membership can affect players without a remaining score.
        var players = dbContext.ContextMembers
            .Where(x => x.ContextId == contextId)
            .Select(x => x.PlayerId);

        if (affected is not null)
            players = players.Where(player => affected.Contains(player));

        await memberStatsPipeline.ExecuteAsync(context, players, token: token);
    }
}