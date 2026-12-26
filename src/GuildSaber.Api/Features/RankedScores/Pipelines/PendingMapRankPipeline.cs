using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.RankedScores.Pipelines;

internal static class PendingMapRankPipeline
{
    private const int BatchSize = 64;

    // Deduplicate under the shared map locks. Sorting prevents two writers from waiting
    // on each other's inserts when they touch the same pending maps in a different order.
    internal static Task QueueAsync(RankedMapId[] mapIds, ServerDbContext dbContext, CancellationToken token)
    {
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Queue rank updates in the scoring transaction.");

        var ids = Array.ConvertAll(mapIds, static id => id.Value);

        const string sql = $$"""
                             INSERT INTO "{{nameof(ServerDbContext.PendingMapRanks)}}"
                                 ("{{nameof(PendingMapRank.RankedMapId)}}", "{{nameof(PendingMapRank.QueuedAt)}}")
                             SELECT id, statement_timestamp() FROM unnest({0}) AS maps(id) ORDER BY id
                             ON CONFLICT ("{{nameof(PendingMapRank.RankedMapId)}}") DO NOTHING
                             """;

        return dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(sql, ids), token);
    }

    internal static async Task DrainAsync(ServerDbContext db, CancellationToken token)
    {
        // Leave maps requeued during this sweep for the next poll, even under sustained imports.
        var through = await db.PendingMapRanks.MaxAsync(x => (DateTimeOffset?)x.QueuedAt, token);

        if (through is null) return;

        var pending = db.PendingMapRanks.Where(x => x.QueuedAt <= through.Value);
        ExceptionDispatchInfo? failure = null;

        while (true)
        {
            var batch = await pending
                .OrderBy(x => x.QueuedAt)
                .ThenBy(x => x.RankedMapId)
                .Take(BatchSize)
                .ToArrayAsync(token);

            if (batch.Length == 0) break;

            try
            {
                await RefreshAsync(db, Array.ConvertAll(batch, x => x.RankedMapId), token);
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                // A failed batch stays queued. Give later maps a chance before reporting the failure.
                failure ??= ExceptionDispatchInfo.Capture(error);
            }

            if (batch.Length < BatchSize) break;

            var last = batch[^1];

            pending = db.PendingMapRanks.Where(x =>
                x.QueuedAt <= through.Value
                && (x.QueuedAt > last.QueuedAt || (x.QueuedAt == last.QueuedAt && x.RankedMapId > last.RankedMapId)));
        }

        failure?.Throw();
    }

    private static Task RefreshAsync(ServerDbContext db, RankedMapId[] batch, CancellationToken token)
    {
        return db.Database.CreateExecutionStrategy().ExecuteAsync(
            (db, batch), static async (state, token) =>
            {
                var (db, batch) = state;

                await using var transaction = await db.Database.BeginTransactionAsync(token);

                // Writers take shared map locks before queuing. Obtain exclusive locks before
                // touching queue rows so a concurrent import either joins this refresh or queues the next one.
                await RankedScoreUpdateRankPipeline.LockMapsAsync(batch, db, token);
                var claimed = await db.PendingMapRanks
                    .Where(x => ((IEnumerable<RankedMapId>)batch).Contains(x.RankedMapId))
                    .ExecuteDeleteAsync(token);

                if (claimed > 0)
                    await RankedScoreUpdateRankPipeline.UpdateLockedMapRanksAsync(batch, db, null, token);

                await transaction.CommitAsync(token);
            }, token);
    }
}