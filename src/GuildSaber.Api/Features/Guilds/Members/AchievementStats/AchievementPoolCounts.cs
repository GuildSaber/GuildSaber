using GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GuildSaber.Api.Features.Guilds.Members.AchievementStats;

internal sealed class AchievementPoolCounts : IDisposable
{
    private const int MaxSnapshots = 128;
    private const int MaxPoolsPerSnapshot = 1024;
    private static readonly TimeSpan _snapshotLifetime = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private readonly MemoryCache _snapshots = new(new MemoryCacheOptions { SizeLimit = MaxSnapshots });

    private sealed class Snapshot
    {
        public readonly Dictionary<AchievementId, int> Counts = [];
        public readonly SemaphoreSlim Gate = new(1, 1);
    }

    public void Dispose() => _snapshots.Dispose();

    public async Task<Dictionary<AchievementId, int>> ReadAsync(
        ServerDbContext db, ContextId contextId, string snapshot, IEnumerable<AchievementId> poolIds,
        CancellationToken token)
    {
        var ids = poolIds.Distinct().ToArray();

        if (ids.Length == 0) return [];
        if (ids.Length > MaxPoolsPerSnapshot) return await CountAsync(db, contextId, ids, token);

        // All progress reads use repeatable read. Share totals only for identical database snapshots.
        var connection = db.Database.GetDbConnection();
        var key = (connection.DataSource, connection.Database, contextId, snapshot);
        Snapshot entry;

        lock (_gate)
        {
            entry = _snapshots.GetOrCreate(key, static item =>
            {
                item.Size = 1;
                item.AbsoluteExpirationRelativeToNow = _snapshotLifetime;
                return new Snapshot();
            })!;
        }

        // Each reader runs its own misses on its existing connection. A cancellation leaves the next
        // reader free to retry, without retaining a request's DbContext or borrowing another connection.
        await entry.Gate.WaitAsync(token);
        try
        {
            var missing = ids.Where(id => !entry.Counts.ContainsKey(id)).ToArray();

            if (entry.Counts.Count + missing.Length > MaxPoolsPerSnapshot)
                return await CountAsync(db, contextId, ids, token);

            if (missing.Length != 0)
                foreach (var (id, count) in await CountAsync(db, contextId, missing, token))
                    entry.Counts.Add(id, count);

            return ids.ToDictionary(id => id, id => entry.Counts[id]);
        }
        finally
        {
            entry.Gate.Release();
        }
    }

    private static Task<Dictionary<AchievementId, int>> CountAsync(
        ServerDbContext db, ContextId contextId, AchievementId[] ids, CancellationToken token)
    {
        var mapCount = AchievementStatMappers.MapCountExpression(db);

        return db.Achievements
            .OfType<PassAchievement>()
            .Where(x => x.ContextId == contextId && ((IEnumerable<AchievementId>)ids).Contains(x.Id))
            .Select(x => new { x.Id, Count = mapCount.Invoke(x) })
            .ToDictionaryAsync(x => x.Id, x => x.Count, token);
    }
}