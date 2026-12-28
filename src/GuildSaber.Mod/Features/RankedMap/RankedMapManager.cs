using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.Mod.Features.GuildSaber.Caching;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Helpers;
using SongCore;
using SongCore.Utilities;
using Zenject;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapResponses;
#if LEGACY_BEATMAP_API
using LevelEndStateType = LevelCompletionResults.LevelEndStateType;
using StandardLevelScenesTransitionSetupData = StandardLevelScenesTransitionSetupDataSO;
#else
using LevelEndStateType = LevelCompletionResultsBase.LevelEndStateType;
#endif

namespace GuildSaber.Mod.Features.RankedMap;

public sealed class RankedMapManager(
    GuildSaberManager guildSaberManager,
    GuildSaberCacheStore cacheStore,
    Func<GuildSaberClient> getClient,
    StandardLevelDetailViewController levelDetailViewController,
    StandardLevelScenesTransitionSetupData standardLevelScenesTransitionSetupData,
    Logger logger) : IInitializable, IDisposable
{
    private const int SongLookupPageSize = 8;
    private static readonly TimeSpan _scoreRefreshDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _rankedMapsCacheDuration = TimeSpan.FromMinutes(15);

    private static readonly Func<string, string>? _getLoadedLevelHash = typeof(Collections)
        .GetMethod("GetCustomLevelHash", [typeof(string)])?.ToDelegate<Func<string, string>>();

    private bool _contentReady;
    private (BeatmapLevel Level, SongHash Hash)? _lastSongHash;
    private int _selectionVersion;
    private GuildSaberSnapshot? _snapshot;

    [field: MaybeNull, AllowNull]
    private Func<BeatmapLevel, string> GetCustomHashMethodVersionAgnostic => field ??= typeof(Hashing).GetMethods()
        .Where(m => m.Name is "ComputeCustomLevelHash" or "GetCustomLevelHash"
                    && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(BeatmapLevel))
        .OrderBy(m => m.Name == "ComputeCustomLevelHash")
        .First(m => m.ReturnType == typeof(string))
        .ToDelegate<Func<BeatmapLevel, string>>();

    internal RankedMapEventData? CurrentSelection { get; private set; }

    /// <summary>Updates the mod UI when a selection starts loading, resolves or closes.</summary>
    internal event Action<RankedMapEventData?>? SelectionChanged;

    /// <summary>Fired when the ranked-map result for a selected beatmap is available.</summary>
    /// <remarks>If the map cannot be resolved to a ranked map, the underlying RankedMapWithScores will be null.</remarks>
    public event Action<RankedMapEventData>? OnMapSelected;

    public void Initialize()
    {
        guildSaberManager.StateChanged += OnRuntimeStateChanged;
        OnRuntimeStateChanged(guildSaberManager.State);
        levelDetailViewController.didChangeDifficultyBeatmapEvent -= OnDifficultyChanged;
        levelDetailViewController.didChangeDifficultyBeatmapEvent += OnDifficultyChanged;
        levelDetailViewController.didChangeContentEvent -= OnContentChanged;
        levelDetailViewController.didChangeContentEvent += OnContentChanged;
        standardLevelScenesTransitionSetupData.didFinishEvent -= OnLevelDidFinish;
        standardLevelScenesTransitionSetupData.didFinishEvent += OnLevelDidFinish;
    }

    public void Dispose()
    {
        _selectionVersion++;
        _contentReady = false;
        _lastSongHash = null;
        CurrentSelection = null;
        _snapshot = null;
        guildSaberManager.StateChanged -= OnRuntimeStateChanged;
        levelDetailViewController.didChangeDifficultyBeatmapEvent -= OnDifficultyChanged;
        levelDetailViewController.didChangeContentEvent -= OnContentChanged;
        standardLevelScenesTransitionSetupData.didFinishEvent -= OnLevelDidFinish;
    }

    private async void OnLevelDidFinish(
        StandardLevelScenesTransitionSetupData level, LevelCompletionResults levelCompletionResults)
    {
        try
        {
            if (levelCompletionResults.levelEndStateType != LevelEndStateType.Cleared)
                return;

            logger.Debug("Refreshing ranked map data after level completion...");

            await RefreshAfterPassAsync(level.beatmapKey, level.beatmapLevel, _scoreRefreshDelay);
        }
        catch (Exception exception)
        {
            logger.Error($"Error refreshing ranked map after level completion: {exception}");
        }
    }

    public void RemoveCachedRankedMaps(ContextId contextId, SongHash hash)
    {
        if (_snapshot is { } snapshot)
            cacheStore.Remove(GetRankedMapsCacheKey(getClient(), contextId, snapshot.PlayerId, hash));
    }

    private void OnDifficultyChanged(StandardLevelDetailViewController controller)
    {
        if (_contentReady) _ = UpdateSelection(controller.beatmapKey, controller.beatmapLevel);
    }

    private void OnContentChanged(
        StandardLevelDetailViewController? controller, StandardLevelDetailViewController.ContentType contentType)
    {
        _contentReady = controller != null
                        && contentType == StandardLevelDetailViewController.ContentType.OwnedAndReady;
        RefreshSelection();
    }

    private void OnRuntimeStateChanged(GuildSaberRuntimeState state)
    {
        var previousSnapshot = _snapshot;
        _snapshot = state is GuildSaberRuntimeState.Ready(var snapshot) ? snapshot : null;

        if (previousSnapshot is not null
            && _snapshot is not null
            && previousSnapshot.PlayerId == _snapshot.PlayerId
            && previousSnapshot.CurrentGuildExtended.Guild.Id == _snapshot.CurrentGuildExtended.Guild.Id
            && previousSnapshot.CurrentContextId == _snapshot.CurrentContextId)
            return;

        RefreshSelection();
    }

    private void RefreshSelection()
        => _ = _contentReady
            ? UpdateSelection(levelDetailViewController.beatmapKey, levelDetailViewController.beatmapLevel)
            : UpdateSelection(default, null);

#if LEGACY_BEATMAP_API
    private static string GetCharacteristicName(BeatmapKey key) => key.beatmapCharacteristic.serializedName;
#else
    private static string GetCharacteristicName(BeatmapKey key) => key.characteristic.SerializedName();
#endif

    private async Task UpdateSelection(BeatmapKey beatmapKey, BeatmapLevel? beatmap)
    {
        var version = ++_selectionVersion;
        var snapshot = _snapshot;
        if (beatmap == null)
        {
            if (CurrentSelection.HasValue) SetSelection(null);
            return;
        }

        if (snapshot is null || GetSongHash(beatmap) is not { } songHash)
        {
            PublishMapSelected(new RankedMapEventData(beatmapKey, SongHash: null, RankedMapWithScores: null, snapshot));
            return;
        }

        RankedMapWithScores? rankedMapWithScores;
        try
        {
            var lookup = FetchRankedMapWithScoresOfPlayer(
                snapshot.CurrentContextId,
                snapshot.PlayerId,
                songHash,
                GetCharacteristicName(beatmapKey),
                beatmapKey.difficulty.ToEDifficulty()
            );
            if (!lookup.IsCompleted)
                SetSelection(new RankedMapEventData(beatmapKey, songHash, RankedMapWithScores: null, snapshot));
            rankedMapWithScores = await lookup;
        }
        catch (Exception exception)
        {
            logger.Error(exception);
            rankedMapWithScores = null;
        }

        if (version != _selectionVersion || _snapshot is null) return;
        PublishMapSelected(new RankedMapEventData(beatmapKey, songHash, rankedMapWithScores, _snapshot));
    }

    /// <summary>Refreshes the cached map score data and member stats after the current map may have changed them.</summary>
    public Task RefreshAfterCurrentRankedMapPassAsync() => _contentReady
        ? RefreshAfterPassAsync(levelDetailViewController.beatmapKey, levelDetailViewController.beatmapLevel,
            TimeSpan.Zero)
        : Task.CompletedTask;

    private async Task RefreshAfterPassAsync(BeatmapKey key, BeatmapLevel? beatmap, TimeSpan delay)
    {
        if (_snapshot is not { } snapshot || beatmap == null || GetSongHash(beatmap) is not { } hash)
            return;

        var client = getClient();
        if (await FetchRankedMapWithScoresOfPlayer(snapshot.CurrentContextId, snapshot.PlayerId, hash,
                GetCharacteristicName(key), key.difficulty.ToEDifficulty()) is null)
            return;

        await Task.Delay(delay);
        if (_snapshot is null) return;

        cacheStore.Remove(GetRankedMapsCacheKey(client, snapshot.CurrentContextId, snapshot.PlayerId, hash));
        if (!IsCurrentSelection()) return;

        await guildSaberManager.RefreshCurrentMemberStatsAsync();
        if (_contentReady && IsCurrentSelection() && CurrentSelection?.SongHash == hash)
            await UpdateSelection(levelDetailViewController.beatmapKey, levelDetailViewController.beatmapLevel);

        bool IsCurrentSelection() => _snapshot is { } current && current.PlayerId == snapshot.PlayerId
                                                              && current.CurrentContextId == snapshot.CurrentContextId
                                                              && ReferenceEquals(client, getClient());
    }

    private SongHash? GetSongHash(BeatmapLevel beatmap)
    {
        if (_lastSongHash is { } cached && ReferenceEquals(cached.Level, beatmap)) return cached.Hash;
        // SongCore already indexed loaded custom levels. Older versions and unindexed levels use the hash fallback.
        if (!SongHash.TryParse(_getLoadedLevelHash?.Invoke(beatmap.levelID), out var hash)
            && !SongHash.TryParse(GetCustomHashMethodVersionAgnostic(beatmap), out hash))
            return null;

        _lastSongHash = (beatmap, hash);
        return hash;
    }

    private void PublishMapSelected(RankedMapEventData eventData)
    {
        SetSelection(eventData);
        OnMapSelected?.Invoke(eventData);
    }

    private void SetSelection(RankedMapEventData? selection)
    {
        CurrentSelection = selection;
        SelectionChanged?.Invoke(selection);
    }

    private async Task<RankedMapWithScores?> FetchRankedMapWithScoresOfPlayer(
        ContextId contextId, PlayerId playerId, SongHash hash, string mode, EDifficulty difficulty)
        => (await FetchRankedMaps(contextId, playerId, hash))
            .FirstOrDefault(map => map.RankedMap.Versions.Any(version =>
                version.Difficulty.GameMode == mode
                && version.Difficulty.Difficulty == difficulty
                && string.Equals(version.Song.Hash, hash, StringComparison.OrdinalIgnoreCase)));

    private async Task<RankedMapWithScores[]> FetchRankedMaps(ContextId contextId, PlayerId playerId, SongHash hash)
    {
        var client = getClient();
        var key = GetRankedMapsCacheKey(client, contextId, playerId, hash);

        try
        {
            // A failure on any page must evict the entire song lookup, including HTTP 429.
            return await cacheStore.GetOrCreateAsync(key, () => FetchSongPagesAsync(client, contextId, playerId, hash),
                _rankedMapsCacheDuration);
        }
        catch (RustExtensions.ErrorException exception)
        {
            logger.Warn(exception.Message);
            return [];
        }
    }

    private static async Task<RankedMapWithScores[]> FetchSongPagesAsync(
        GuildSaberClient client, ContextId contextId, PlayerId playerId, SongHash hash)
    {
        var filters = new RankedMapRequests.Filters(Search: hash);
        var options = new PaginatedRequestOptions<RankedMapRequests.ERankedMapSorter>(PageSize: SongLookupPageSize);
        var page = await client.RankedMaps.GetWithScoresAsync(contextId, playerId, filters, options).Unwrap();
        var lastPage = page.TotalPages;
        List<RankedMapWithScores>? maps = null;

        // A single hash can span several game modes. Most songs fit on the first page.
        while (page.Data.Length == SongLookupPageSize && page.HasNextPage && options.Page < lastPage)
        {
            maps ??= [.. page.Data];
            options.Page++;
            page = await client.RankedMaps.GetWithScoresAsync(contextId, playerId, filters, options).Unwrap();
            maps.AddRange(page.Data);
        }

        return maps?.ToArray() ?? page.Data;
    }

    private static string GetRankedMapsCacheKey(GuildSaberClient client, ContextId contextId, PlayerId playerId,
                                                SongHash hash)
        => $"ranked-maps:{client.HttpClient.BaseAddress}:{contextId.Value}:{playerId}:{hash}";
}