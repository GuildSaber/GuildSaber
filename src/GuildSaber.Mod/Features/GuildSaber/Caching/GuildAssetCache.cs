using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GuildSaber.CSharpClient;
using IPA.Utilities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GuildSaber.Mod.Features.GuildSaber.Caching;

public sealed class GuildAssetCache(
    GuildSaberCacheStore cacheStore,
    Func<GuildSaberClient> getClient,
    Logger logger) : IDisposable
{
    private const string RoundedGuildIconCacheKeyPrefix = "rounded-guild-icon:";
    private const string RoundedCategoryIconCacheKeyPrefix = "rounded-category-icon:";
    private const string PlayerAvatarCacheKeyPrefix = "player-avatar:";

    // Zenject disposes this cache on the Unity thread, which also owns texture creation and registration.
    private readonly List<Texture2D> _ownedTextures = [];
    private readonly SemaphoreSlim _thumbnailSlots = new(2);
    private bool _disposed;

    public void Dispose()
    {
        _disposed = true;
        foreach (var texture in _ownedTextures)
            Object.Destroy(texture);
        _ownedTextures.Clear();
    }

    public Task<Texture2D?> GetOrFetchRoundedGuildIcon(GuildId guildId) => GetOrFetchCachedTextureAsync(
        $"{RoundedGuildIconCacheKeyPrefix}{guildId}", getClient().Guilds.GetLogoUrl(guildId));

    public Task<Texture2D?> GetOrFetchRoundedCategoryIcon(CategoryId categoryId) => GetOrFetchCachedTextureAsync(
        $"{RoundedCategoryIconCacheKeyPrefix}{categoryId}", getClient().Categories.GetLogoUrl(categoryId));

    public Task<Texture2D?> GetOrFetchPlayerAvatar(PlayerId playerId, string avatarUrl)
        => Uri.TryCreate(avatarUrl, UriKind.Absolute, out var uri)
            ? GetOrFetchCachedTextureAsync($"{PlayerAvatarCacheKeyPrefix}{playerId}", uri)
            : Task.FromResult<Texture2D?>(null);

    private async Task<Texture2D?> GetOrFetchCachedTextureAsync(string key, Uri uri)
    {
        await UnityGame.SwitchToMainThreadAsync();
        if (_disposed) return null;

        var cacheKey = $"{key}:{uri}";
        var texture = await cacheStore.GetOrCreateAsync(cacheKey, () => FetchTextureAsync(uri));
        if (_disposed) return null;
        if (texture == null) cacheStore.Remove(cacheKey);
        return texture;
    }

    private async Task<Texture2D?> FetchTextureAsync(Uri uri)
    {
        await _thumbnailSlots.WaitAsync();
        Texture2D? texture = null;
        try
        {
            if (_disposed) return null;
            var client = getClient().HttpClient;
            var thumbnail = await Task.Run(async () =>
            {
                using var timeout = new CancellationTokenSource(client.Timeout);
                using var response =
                    await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                // ResponseHeadersRead ends HttpClient's timeout before the body has been read.
                using var registration = timeout.Token.Register(response.Dispose);
                await response.Content.LoadIntoBufferAsync(8 * 1024 * 1024);
                using var stream = await response.Content.ReadAsStreamAsync();
                return RoundedThumbnail.Decode(stream);
            });
            if (_disposed) return null;

            texture = new Texture2D(thumbnail.Width, thumbnail.Height, TextureFormat.RGBA32, false);
            texture.SetPixelData(thumbnail.Pixels, mipLevel: 0);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _ownedTextures.Add(texture);
            return texture;
        }
        catch (Exception exception)
        {
            if (texture != null) Object.Destroy(texture);
            logger.Warn($"Failed to load image from {uri}: {exception.Message}");
            return null;
        }
        finally
        {
            _thumbnailSlots.Release();
        }
    }
}