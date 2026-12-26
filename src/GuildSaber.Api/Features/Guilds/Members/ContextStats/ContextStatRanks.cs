using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Members.ContextStats;

public sealed class ContextStatRanks(IServiceScopeFactory scopes, IHostApplicationLifetime? lifetime = null)
{
    private const int BatchSize = 512;

    // Filter the requested players outside both windows so everyone in the context contributes to each rank.
    private const string RankSql =
        $$"""
          SELECT "{{nameof(MemberPointStat.Id)}}",
              RANK() OVER (pool ORDER BY "{{nameof(MemberPointStat.Points)}}" DESC)::int AS "PointRank",
              RANK() OVER (pool ORDER BY "{{nameof(MemberPointStat.PassCount)}}" DESC)::int AS "PassRank"
          FROM "{{nameof(ServerDbContext.MemberPointStats)}}"
          WHERE "{{nameof(MemberPointStat.ContextId)}}" = {0}
          WINDOW pool AS (PARTITION BY "{{nameof(MemberPointStat.PointId)}}", "{{nameof(MemberPointStat.CategoryId)}}")
          """;

    private readonly Lock _gate = new();
    private readonly Dictionary<ContextId, Queue<Request>> _pending = [];

    internal sealed record RankedStat(
        PlayerId PlayerId,
        PointId PointId,
        CategoryId? CategoryId,
        float Points,
        string Name,
        int PassCount,
        int PointRank,
        int PassRank);

    private sealed record Rank(int Id, int PointRank, int PassRank);

    private sealed record Request(PlayerId PlayerId, CancellationToken Token)
    {
        public TaskCompletionSource<RankedStat[]> Result { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal Task<RankedStat[]> GetAsync(ContextId contextId, PlayerId playerId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var request = new Request(playerId, token);

        lock (_gate)
        {
            if (_pending.TryGetValue(contextId, out var queue))
            {
                queue.Enqueue(request);
                return request.Result.Task.WaitAsync(token);
            }

            _pending.Add(contextId, new Queue<Request>([request]));
        }

        _ = DrainAsync(contextId);
        return request.Result.Task.WaitAsync(token);
    }

    private async Task DrainAsync(ContextId contextId)
    {
        while (true)
        {
            // Seal the batch before reading. Later requests may need to see writes committed during this query.
            List<Request> batch = [];

            lock (_gate)
            {
                var queue = _pending[contextId];

                while (batch.Count < BatchSize && queue.TryDequeue(out var request))
                    if (!request.Token.IsCancellationRequested)
                        batch.Add(request);

                if (batch.Count == 0)
                {
                    _pending.Remove(contextId);
                    return;
                }
            }

            try
            {
                var stats = await ReadAsync(contextId, batch);
                var players = stats.ToLookup(x => x.PlayerId);

                foreach (var request in batch)
                    request.Result.SetResult(players[request.PlayerId].ToArray());
            }
            catch (OperationCanceledException exception)
            {
                foreach (var request in batch)
                    request.Result.TrySetCanceled(exception.CancellationToken);
            }
            catch (Exception exception)
            {
                foreach (var request in batch)
                    request.Result.TrySetException(exception);
            }
        }
    }

    private async Task<RankedStat[]> ReadAsync(ContextId contextId, List<Request> batch)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
        var contextStats = db.MemberPointStats.Where(x => x.ContextId == contextId);

        // A single player's indexed counts avoid sorting the whole context on an isolated request.
        if (batch is [var request])
        {
            var memberStats = contextStats.Where(x => x.PlayerId == request.PlayerId);
            var referencePoints = memberStats
                .Where(x => x.CategoryId == null)
                .OrderBy(x => x.PointId)
                .Select(x => (PointId?)x.PointId);

            return await memberStats
                .OrderBy(x => x.PointId)
                .ThenBy(x => x.CategoryId != null)
                .ThenBy(x => x.CategoryId)
                .Select(stat => new RankedStat(
                    stat.PlayerId, stat.PointId, stat.CategoryId, stat.Points, stat.Point.Info.Name, stat.PassCount,
                    contextStats.Count(other => other.PointId == stat.PointId
                                                && other.CategoryId == stat.CategoryId
                                                && other.Points > stat.Points) + 1,
                    stat.PointId == referencePoints.FirstOrDefault()
                        ? contextStats.Count(other => other.PointId == stat.PointId
                                                      && other.CategoryId == stat.CategoryId
                                                      && other.PassCount > stat.PassCount) + 1
                        : 0))
                .ToArrayAsync(request.Token);
        }

        var playerIds = batch.Select(x => x.PlayerId).Distinct().ToArray();
        var ranks = db.Database.SqlQueryRaw<Rank>(RankSql, contextId.Value);

        return await contextStats
            .Where(x => ((IEnumerable<PlayerId>)playerIds).Contains(x.PlayerId))
            .Join(ranks, stat => stat.Id, rank => rank.Id, (stat, rank) => new { stat, rank })
            .OrderBy(x => x.stat.PointId)
            .ThenBy(x => x.stat.CategoryId != null)
            .ThenBy(x => x.stat.CategoryId)
            .Select(x => new RankedStat(
                x.stat.PlayerId, x.stat.PointId, x.stat.CategoryId, x.stat.Points, x.stat.Point.Info.Name,
                x.stat.PassCount, x.rank.PointRank, x.rank.PassRank))
            .ToArrayAsync(lifetime?.ApplicationStopping ?? CancellationToken.None);
    }
}