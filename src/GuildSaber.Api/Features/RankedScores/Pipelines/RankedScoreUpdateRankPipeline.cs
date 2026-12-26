using System.Runtime.CompilerServices;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.RankedScores.Pipelines;

public static class RankedScoreUpdateRankPipeline
{
    private const int RankUpdateBatchSize = 16;

    // The other two-integer advisory key namespaces are Discord linking (1) and ScoreSaber imports (2).
    private const int PlayerLockNamespace = 0;
    private const int ContextLockNamespace = 3;

    private const string LockMapContextsSql =
        $$"""
          SELECT pg_advisory_xact_lock_shared({1}, context_id)
          FROM (
              SELECT DISTINCT "{{nameof(RankedMap.ContextId)}}" AS context_id
              FROM "{{nameof(ServerDbContext.RankedMaps)}}"
              WHERE "{{nameof(RankedMap.Id)}}" = ANY({0})
          ) contexts
          ORDER BY context_id;
          """;

    // Map IDs are positive bigint values. Reserve negative advisory keys for their score writes.
    private const string LockMapsSql =
        "SELECT pg_advisory_xact_lock(-id) FROM unnest({0}) AS maps(id) ORDER BY id";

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
              WHERE "{{nameof(RankedScore.RankedMapId)}}" = ANY({0})
                  AND ({1} = 0 OR "{{nameof(RankedScore.PointId)}}" = {1})
                  AND "{{nameof(RankedScore.IsSelected)}}"
                  AND "{{nameof(RankedScore.Type)}}" IN ({{(int)RankedScore.ERankedScoreType.Valid}}, {{(int)RankedScore.ERankedScoreType.Accepted}})
          ) subquery
          WHERE rs."{{nameof(RankedScore.Id)}}" = subquery."{{nameof(RankedScore.Id)}}"
              AND rs."{{nameof(PointGivingRankedScore.Rank)}}" IS DISTINCT FROM subquery."NewRank"
          """;

    /// <summary>
    ///     Updates the ranks for all allowed ranked scores on given ranked maps.
    /// </summary>
    /// <param name="rankedMapIds">
    ///     The ranked map IDs to update the ranks for.
    /// </param>
    /// <param name="dbContext">
    ///     The database context to use for the operation.
    /// </param>
    /// <param name="pointId">Limits the rank update to one point when supplied.</param>
    /// <param name="token">Cancels lock acquisition and rank updates.</param>
    public static async ValueTask UpdateRanksForRankedMapsAsync(
        IEnumerable<RankedMapId> rankedMapIds,
        ServerDbContext dbContext, PointId? pointId = null, CancellationToken token = default)
    {
        var batches = rankedMapIds
            .Distinct()
            .OrderBy(x => x.Value)
            .Chunk(RankUpdateBatchSize);

        foreach (var batch in batches)
            await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
                (dbContext, batch, pointId),
                static async (state, cancellationToken) =>
                {
                    await using var transaction = await state.dbContext.Database
                        .BeginTransactionAsync(cancellationToken);

                    await LockMapsAsync(state.batch, state.dbContext, cancellationToken);
                    await UpdateLockedMapRanksAsync(
                        state.batch, state.dbContext, state.pointId, cancellationToken);

                    await transaction.CommitAsync(cancellationToken);
                }, token);
    }

    /// <summary>Exclude a membership removal while scoring, including a player's first score on a map.</summary>
    /// <remarks>
    ///     Take this lock before any map locks. A removal or a history sharing the map locks needs exclusive
    ///     player access. PostgreSQL's two-integer keys are separate from the bigint keys used for map locks.
    /// </remarks>
    internal static Task LockPlayerAsync(
        PlayerId playerId, ServerDbContext dbContext, bool exclusive, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Player score locks require an active transaction.");

        return exclusive
            ? dbContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock({PlayerLockNamespace}, {playerId.Value})", token)
            : dbContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared({PlayerLockNamespace}, {playerId.Value})", token);
    }

    internal static Task LockPlayerAndMapsAsync(
        PlayerId playerId, RankedMapId[] mapIds, ServerDbContext dbContext, bool deferRanks, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Score locks require an active transaction.");

        var ids = Array.ConvertAll(mapIds, static id => id.Value);

        // A deferred history changes only this player's selections. Exclude competing writes
        // for the same player while allowing other players on the same maps to score in parallel.
        const string deferredSql =
            "SELECT pg_advisory_xact_lock({2}, {3});\n" + LockMapContextsSql +
            "\nSELECT pg_advisory_xact_lock_shared(-id) FROM unnest({0}) AS maps(id) ORDER BY id";
        const string immediateSql =
            "SELECT pg_advisory_xact_lock_shared({2}, {3});\n" + LockMapContextsSql + "\n" + LockMapsSql;

        return dbContext.Database.ExecuteSqlAsync(
            FormattableStringFactory.Create(deferRanks ? deferredSql : immediateSql,
                ids, ContextLockNamespace, PlayerLockNamespace, playerId.Value), token);
    }

    internal static Task LockPlayersAsync(
        IEnumerable<PlayerId> playerIds, ServerDbContext dbContext, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Player score locks require an active transaction.");

        var ids = playerIds
            .Select(id => id.Value)
            .Distinct()
            .Order()
            .ToArray();

        return dbContext.Database.ExecuteSqlAsync(
            $"""
             SELECT pg_advisory_xact_lock_shared({PlayerLockNamespace}, id)
             FROM unnest({ids}) AS players(id) ORDER BY id
             """, token);
    }

    /// <summary>Share each affected context, then serialize score writes per map in ascending ID order.</summary>
    internal static Task LockMapsAsync(
        IEnumerable<RankedMapId> rankedMapIds, ServerDbContext dbContext, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Map score locks require an active transaction.");

        var ids = rankedMapIds
            .Select(id => id.Value)
            .Distinct()
            .ToArray();

        return ids.Length == 0
            ? Task.CompletedTask
            : dbContext.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(LockMapContextsSql + "\n" + LockMapsSql, ids, ContextLockNamespace),
                token);
    }

    /// <summary>Wait for all map writers with one exclusive lock, regardless of the context's map count.</summary>
    internal static Task LockContextMapsAsync(ContextId contextId, ServerDbContext dbContext, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Map score locks require an active transaction.");

        return dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock({ContextLockNamespace}, {contextId.Value})", token);
    }

    internal static Task UpdateLockedMapRanksAsync(
        IEnumerable<RankedMapId> rankedMapIds, ServerDbContext dbContext, PointId? pointId,
        CancellationToken token)
    {
        var ids = rankedMapIds
            .Select(id => id.Value)
            .ToArray();

        return ids.Length == 0
            ? Task.CompletedTask
            : dbContext.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(_updateAllowedRankedScoresRankFormattableString,
                    ids, pointId?.Value ?? 0), token);
    }
}