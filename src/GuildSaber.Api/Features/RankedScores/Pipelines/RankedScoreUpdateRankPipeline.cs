using System.Runtime.CompilerServices;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.RankedScores.Pipelines;

public static class RankedScoreUpdateRankPipeline
{
    private static readonly string _updateAllowedRankedScoresRankFormattableString =
        $$"""
          UPDATE "{{nameof(ServerDbContext.RankedScores)}}" rs
          SET "{{nameof(PointGivingRankedScore.Rank)}}" = subquery."NewRank"
          FROM (
              SELECT 
                  "{{nameof(RankedScore.Id)}}", 
                  DENSE_RANK() OVER (
                      PARTITION BY "{{nameof(RankedScore.RankedMapId)}}", "{{nameof(RankedScore.PointId)}}"
                      ORDER BY "{{nameof(ScoredRankedScore.RawPoints)}}" DESC, "{{nameof(RankedScore.EffectiveScore)}}" DESC
                  ) AS "NewRank"
              FROM "{{nameof(ServerDbContext.RankedScores)}}"
              WHERE "{{nameof(RankedScore.RankedMapId)}}" = {0}
                  AND ({1} = 0 OR "{{nameof(RankedScore.PointId)}}" = {1})
                  AND "{{nameof(RankedScore.IsSelected)}}"
                  AND "{{nameof(RankedScore.Type)}}" IN ({{(int)RankedScore.ERankedScoreType.Valid}}, {{(int)RankedScore.ERankedScoreType.Accepted}})
          ) subquery
          WHERE rs."{{nameof(RankedScore.Id)}}" = subquery."{{nameof(RankedScore.Id)}}"
              AND rs."{{nameof(PointGivingRankedScore.Rank)}}" IS DISTINCT FROM subquery."NewRank"
          """;

    /// <summary>
    /// Updates the ranks for all allowed ranked scores on given ranked maps.
    /// </summary>
    /// <param name="rankedMapIds">
    /// The ranked map IDs to update the ranks for.
    /// </param>
    /// <param name="dbContext">
    /// The database context to use for the operation.
    /// </param>
    /// <param name="pointId">Limits the rank update to one point when supplied.</param>
    /// <param name="token">Cancels lock acquisition and rank updates.</param>
    public static async ValueTask UpdateRanksForRankedMapsAsync(
        IEnumerable<RankedMapId> rankedMapIds,
        ServerDbContext dbContext, PointId? pointId = null, CancellationToken token = default)
    {
        foreach (var rankedMapId in rankedMapIds.Distinct().OrderBy(x => x.Value))
            await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
                (dbContext, rankedMapId, pointId),
                static async (state, cancellationToken) =>
                {
                    await using var transaction = await state.dbContext.Database
                        .BeginTransactionAsync(cancellationToken);

                    await LockMapsAsync([state.rankedMapId], state.dbContext, cancellationToken);
                    await UpdateLockedMapRanksAsync(
                        [state.rankedMapId], state.dbContext, state.pointId, cancellationToken);

                    await transaction.CommitAsync(cancellationToken);
                }, token);
    }

    /// <summary>Exclude a membership removal while scoring, including a player's first score on a map.</summary>
    /// <remarks>
    /// Take this lock before any map locks. Scorers share it. Removal needs exclusive access to discover every
    /// affected map. PostgreSQL's two-integer keys are separate from the bigint keys used for map locks.
    /// </remarks>
    internal static Task LockPlayerAsync(
        PlayerId playerId, ServerDbContext dbContext, bool exclusive, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Player score locks require an active transaction.");

        return exclusive
            ? dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(0, {playerId.Value})", token)
            : dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(0, {playerId.Value})", token);
    }

    /// <summary>Serializes score reads and writes per map across workers and API instances.</summary>
    /// <remarks>Acquire every affected map in the same order, before reading candidate scores.</remarks>
    internal static async Task LockMapsAsync(
        IEnumerable<RankedMapId> rankedMapIds, ServerDbContext dbContext, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Map score locks require an active transaction.");

        foreach (var rankedMapId in rankedMapIds.Distinct().OrderBy(x => x.Value))
            // Map IDs are positive bigint values; reserve negative advisory keys for their score writes.
            await dbContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock({-rankedMapId.Value})", token);
    }

    /// <summary>Acquire the same ordered map locks in one round trip when removing an entire ranking.</summary>
    internal static Task LockContextMapsAsync(ContextId contextId, ServerDbContext dbContext, CancellationToken token)
    {
        const string sql = $$"""
                             SELECT pg_advisory_xact_lock(-maps."{{nameof(RankedMap.Id)}}")
                             FROM (
                                 SELECT "{{nameof(RankedMap.Id)}}"
                                 FROM "{{nameof(ServerDbContext.RankedMaps)}}"
                                 WHERE "{{nameof(RankedMap.ContextId)}}" = {0}
                                 ORDER BY "{{nameof(RankedMap.Id)}}"
                             ) maps
                             """;

        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Map score locks require an active transaction.");

        return dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(sql, contextId.Value), token);
    }

    internal static async Task UpdateLockedMapRanksAsync(
        IEnumerable<RankedMapId> rankedMapIds, ServerDbContext dbContext, PointId? pointId,
        CancellationToken token)
    {
        foreach (var rankedMapId in rankedMapIds)
            await dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                _updateAllowedRankedScoresRankFormattableString,
                rankedMapId.Value, pointId?.Value ?? 0
            ), token);
    }
}