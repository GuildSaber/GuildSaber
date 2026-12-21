using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Players;
using Microsoft.Extensions.Caching.Memory;

namespace GuildSaber.Api.Features.Players;

public sealed class PlatformPlayerLookup : IDisposable
{
    private static readonly MemoryCacheEntryOptions _entryOptions = new()
    {
        Size = 1,
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
    };

    // Both live feeds include players who have never joined GuildSaber.
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 32_768 });
    private readonly Lock _gate = new();
    private long _revision;

    public void Dispose() => _cache.Dispose();

    public async ValueTask<PlayerId?> FindByPlatformAsync(
        ServerDbContext db, PlatformAccountId id, CancellationToken token)
    {
        if (_cache.TryGetValue((ulong)id, out PlayerId? cached)) return cached;

        var revision = Volatile.Read(ref _revision);
        var playerId = await db.FindByPlatformAsync(id, token);

        lock (_gate)
        {
            // An account change may have committed while this lookup was in flight.
            if (revision == _revision) _cache.Set((ulong)id, playerId, _entryOptions);
        }

        return playerId;
    }

    internal void Invalidate(PlayerLinkedAccounts previous, PlayerLinkedAccounts current)
    {
        if (previous == current) return;

        lock (_gate)
        {
            _revision++;
            Remove(previous);
            Remove(current);
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _revision++;
            _cache.Clear();
        }
    }

    private void Remove(PlayerLinkedAccounts accounts)
    {
        if (accounts.SteamId is { } steam) _cache.Remove((ulong)steam);
        if (accounts.MetaPCId is { } meta) _cache.Remove((ulong)meta);
        if (accounts.BeatLeaderNativeId is { } quest) _cache.Remove((ulong)quest);
        if (accounts.ScoreSaberNativeId is { } native) _cache.Remove((ulong)native);
        if (accounts.BeatLeaderId is { } beatLeader) _cache.Remove((ulong)beatLeader);
        if (accounts.ScoreSaberId is { } scoreSaber) _cache.Remove((ulong)scoreSaber);
    }
}