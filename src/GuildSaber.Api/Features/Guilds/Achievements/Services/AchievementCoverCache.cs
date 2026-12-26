using System.Net;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Settings;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Polly;

namespace GuildSaber.Api.Features.Guilds.Achievements.Services;

public sealed class AchievementCoverCache(
    IHttpClientFactory clients,
    IOptions<LinkSettings> links,
    HybridCache cache) : IDisposable
{
    private const int CoverCacheSizeBytes = 32 * 1024 * 1024;

    // Charge a small entry even for a missing image so repeated 404s cannot fill the cache without a bound.
    private const int MissingCoverSizeBytes = 128;
    private static readonly TimeSpan _downloadTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _missingCoverLifetime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _coverLifetime = TimeSpan.FromMinutes(1);

    // Let HybridCache share in-flight downloads and cancellation, but give encoded covers their own byte limit.
    private static readonly HybridCacheEntryOptions _downloadOptions = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCache | HybridCacheEntryFlags.DisableDistributedCache
    };

    private readonly MemoryCache _covers = new(new MemoryCacheOptions { SizeLimit = CoverCacheSizeBytes });
    private readonly Lock _gate = new();
    private long _revision;

    public void Dispose() => _covers.Dispose();

    public ValueTask<string?> GetAsync(AchievementId achievementId, CancellationToken token)
    {
        if (_covers.TryGetValue(achievementId, out string? image)) return ValueTask.FromResult(image);

        var revision = Volatile.Read(ref _revision);

        return cache.GetOrCreateAsync($"AchievementCover_{achievementId}_{revision}",
            (service: this, achievementId, revision),
            static (state, token) => state.service.DownloadAsync(state.achievementId, state.revision, token),
            _downloadOptions, cancellationToken: token);
    }

    public void Invalidate(AchievementId achievementId)
    {
        lock (_gate)
        {
            // A later request must neither join an older download nor reuse its result.
            _revision++;
            _covers.Remove(achievementId);
        }
    }

    private async ValueTask<string?> DownloadAsync(AchievementId achievementId, long revision, CancellationToken token)
    {
        if (_covers.TryGetValue(achievementId, out string? cached)) return cached;

        var uri = new Uri(links.Value.CdnBaseUri, $"achievements/{achievementId}/cover.png");
        using var client = clients.CreateClient();
        string? image;

        // The cover is optional. Don't spend the playlist client's timeout on CDN retries.
        client.Timeout = _downloadTimeout;
        client.MaxResponseContentBufferSize = ImageUploadLimits.MaxBytes;
        try
        {
            var bytes = await client.GetByteArrayAsync(uri, token);

            if (bytes.Length == 0) return null;

            image = $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            // Many achievements have no cover. A successful upload also evicts this entry.
            image = null;
        }
        catch (Exception exception) when (!token.IsCancellationRequested
                                          && exception is HttpRequestException or OperationCanceledException
                                                                               or ExecutionRejectedException)
        {
            return null;
        }

        lock (_gate)
        {
            if (revision == _revision)
                _covers.Set(achievementId, image, new MemoryCacheEntryOptions
                {
                    Size = image is null ? MissingCoverSizeBytes : image.Length * sizeof(char),
                    AbsoluteExpirationRelativeToNow = image is null ? _missingCoverLifetime : _coverLifetime
                });
        }

        return image;
    }
}