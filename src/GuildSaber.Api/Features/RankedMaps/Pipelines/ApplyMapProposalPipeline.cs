using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.RankedMaps.Pipelines;

/// <summary>Refreshes scores and member stats after a proposal's database transaction has committed.</summary>
public sealed class ApplyMapProposalPipeline(
    ServerDbContext dbContext,
    AddRankedMapPipeline addRankedMapPipeline,
    EditRankedMapPipeline editRankedMapPipeline,
    MemberStatsPipeline memberStatsPipeline)
{
    public async Task ExecuteAsync(
        RankedMapId rankedMapId, SongDifficultyId[] addedDifficultyIds, bool fetchLeaderboardScores = true,
        bool refreshMemberStats = true, bool removedDifficulties = false, CancellationToken token = default)
    {
        var context = await dbContext.RankedMaps
            .Where(x => x.Id == rankedMapId)
            .Include(x => x.Context.Points)
            .Select(x => x.Context)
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

        if (fetchLeaderboardScores)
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

        // Stored scores are recalculated even when leaderboard downloads are disabled.
        await editRankedMapPipeline.ExecuteAsync(rankedMapId, refreshMemberStats: false, token);

        if (!refreshMemberStats)
            return;

        // Removed versions and changed achievement/category membership can affect players without a remaining score.
        var players = dbContext.ContextMembers
            .Where(x => x.ContextId == context.Id)
            .Select(x => x.PlayerId);

        await memberStatsPipeline.ExecuteAsync(context, players, token: token);
    }

    internal static Task<int> DeleteObsoleteScoresAsync(
        ServerDbContext db, RankedMapId mapId, RankedMapId? targetId, CancellationToken token)
        => db.RankedScores
            .Where(score => (score.RankedMapId == mapId || score.RankedMapId == targetId)
                            && !db.MapVersions.Any(version => version.RankedMapId == score.RankedMapId
                                                              && version.SongDifficultyId == score.SongDifficultyId))
            .ExecuteDeleteAsync(token);

    public async Task ExecuteUnrankingAsync(ContextId contextId, CancellationToken token)
    {
        var context = await dbContext.Contexts.Include(x => x.Points)
            .SingleOrDefaultAsync(x => x.Id == contextId, token);

        if (context is null) return;

        await memberStatsPipeline.ExecuteAsync(context,
            dbContext.ContextMembers.Where(x => x.ContextId == contextId).Select(x => x.PlayerId), token: token);
    }
}