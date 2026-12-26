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
            await ExecuteAsync(accepted.RankedMapId, accepted.AddedDifficultyIds,
                fetchLeaderboardScores, refreshMemberStats, accepted.RemovedDifficulties, token);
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

    public async Task ExecuteAsync(
        RankedMapId rankedMapId, SongDifficultyId[] addedDifficultyIds, bool fetchLeaderboardScores = true,
        bool refreshMemberStats = true, bool removedDifficulties = false, CancellationToken token = default)
    {
        var context = await dbContext.RankedMaps
            .Where(x => x.Id == rankedMapId)
            .Select(x => x.Context)
            .Select(MemberStatsContext.Project())
            .SingleOrDefaultAsync(token);

        if (context is null)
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

        try
        {
            if (fetchLeaderboardScores)
                await ImportLeaderboardScoresAsync(rankedMapId, addedDifficultyIds, token);
        }
        finally
        {
            // The proposal is committed. Score stored plays even if a leaderboard import fails.
            if (!token.IsCancellationRequested)
            {
                await editRankedMapPipeline.ExecuteAsync(rankedMapId, false, token);

                if (refreshMemberStats)
                    await RefreshMembersAsync(context, token);
            }
        }

        token.ThrowIfCancellationRequested();
    }

    private async Task ImportLeaderboardScoresAsync(
        RankedMapId rankedMapId, SongDifficultyId[] addedDifficultyIds, CancellationToken token)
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
            await addRankedMapPipeline.ExecuteAsync(difficulty, token);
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

    public async Task ExecuteUnrankingAsync(ContextId contextId, CancellationToken token)
    {
        var context = await dbContext.Contexts
            .Where(x => x.Id == contextId)
            .Select(MemberStatsContext.Project())
            .SingleOrDefaultAsync(token);

        if (context is not null)
            await RefreshMembersAsync(context, token);
    }

    private Task RefreshMembersAsync(MemberStatsContext context, CancellationToken token)
    {
        // Removed versions and changed achievement/category membership can affect players without a remaining score.
        var players = dbContext.ContextMembers
            .Where(x => x.ContextId == context.Id)
            .Select(x => x.PlayerId);

        return memberStatsPipeline.ExecuteAsync(context, players, token: token);
    }
}