using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Shared;
using GuildSaber.CSharpClient;
using GuildSaber.Mod.Features.GuildSaber.Caching;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Helpers;
using SongCore;
using SongCore.Utilities;
using Zenject;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapResponses;

namespace GuildSaber.Mod.Features.RankedMap;

public sealed class RankedMapManager(
    GuildSaberManager guildSaberManager,
    GuildSaberCacheStore cacheStore,
    Func<GuildSaberClient> getClient,
    StandardLevelDetailViewController levelDetailViewController,
    StandardLevelScenesTransitionSetupDataSO standardLevelScenesTransitionSetupData,
    Logger logger) : IInitializable, IDisposable
{
    private static readonly TimeSpan _rankedMapsCacheDuration = TimeSpan.FromMinutes(15);

    private static readonly Func<string, string>? _getLoadedLevelHash = typeof(Collections)
        .GetMethod("GetCustomLevelHash", [typeof(string)])?.ToDelegate<Func<string, string>>();

    private RankedMapEventData? _currentMapSelection;

    private (BeatmapLevel Level, SongHash Hash)? _lastSongHash;
    private int _selectionVersion;
    private GuildSaberSnapshot? _snapshot;

    [field: MaybeNull, AllowNull]
    private Func<BeatmapLevel, string> GetCustomHashMethodVersionAgnostic => field ??= typeof(Hashing).GetMethods()
        .Where(m => m.Name is "ComputeCustomLevelHash" or "GetCustomLevelHash" &&
                    m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(BeatmapLevel))
        .OrderBy(m => m.Name == "ComputeCustomLevelHash")
        .First(m => m.ReturnType == typeof(string))
        .ToDelegate<Func<BeatmapLevel, string>>();

    /// <summary>Fired when a new map selection is available (including changes in difficulty/content).</summary>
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
        _lastSongHash = null;
        _currentMapSelection = null;
        _snapshot = null;
        guildSaberManager.StateChanged -= OnRuntimeStateChanged;
        levelDetailViewController.didChangeDifficultyBeatmapEvent -= OnDifficultyChanged;
        levelDetailViewController.didChangeContentEvent -= OnContentChanged;
        standardLevelScenesTransitionSetupData.didFinishEvent -= OnLevelDidFinish;
    }

    private async void OnLevelDidFinish(
        StandardLevelScenesTransitionSetupDataSO _, LevelCompletionResults levelCompletionResults)
    {
        try
        {
            if (levelCompletionResults.levelEndStateType != LevelCompletionResults.LevelEndStateType.Cleared)
                return;

            logger.Debug("Refreshing ranked map data after level completion...");

            await RefreshAfterCurrentRankedMapPassAsync(TimeSpan.FromSeconds(5));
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
        => _ = UpdateSelection(controller.beatmapKey, controller.beatmapLevel);

    private void OnContentChanged(
        StandardLevelDetailViewController controller, StandardLevelDetailViewController.ContentType contentType)
    {
        if (contentType != StandardLevelDetailViewController.ContentType.OwnedAndReady) return;
        _ = UpdateSelection(controller.beatmapKey, controller.beatmapLevel);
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

        _ = UpdateSelection(levelDetailViewController.beatmapKey, levelDetailViewController.beatmapLevel);
    }

    private Task UpdateSelection(BeatmapKey beatmapKey, BeatmapLevel? beatmap)
        => UpdateSelection(beatmapKey, beatmap, ++_selectionVersion);

    private async Task UpdateSelection(BeatmapKey beatmapKey, BeatmapLevel? beatmap, int version)
    {
        var snapshot = _snapshot;
        if (snapshot is null || beatmap == null || GetSongHash(beatmap) is not { } songHash)
        {
            if (version == _selectionVersion)
                PublishMapSelected(new RankedMapEventData(
                    beatmapKey,
                    SongHash: null,
                    RankedMapWithScores: null,
                    snapshot));
            return;
        }

        RankedMapWithScores? rankedMapWithScores;
        try
        {
            rankedMapWithScores = await FetchRankedMapWithScoresOfPlayer(
                snapshot.CurrentContextId,
                snapshot.PlayerId,
                songHash,
                beatmapKey.beatmapCharacteristic.serializedName,
                beatmapKey.difficulty.ToEDifficulty()
            );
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
    public Task RefreshAfterCurrentRankedMapPassAsync() => RefreshAfterCurrentRankedMapPassAsync(TimeSpan.Zero);

    private async Task RefreshAfterCurrentRankedMapPassAsync(TimeSpan delay)
    {
        if (_snapshot is not { } snapshot || levelDetailViewController == null ||
            _currentMapSelection is not { RankedMapWithScores: not null, SongHash: { } songHash } selection)
            return;

        var beatmap = levelDetailViewController.beatmapLevel;
        if (beatmap == null || !selection.BeatmapKey.Equals(levelDetailViewController.beatmapKey) ||
            GetSongHash(beatmap) != songHash)
            return;

        var version = _selectionVersion;
        var client = getClient();
        await Task.Delay(delay);
        if (_snapshot is null || _snapshot.PlayerId != snapshot.PlayerId ||
            _snapshot.CurrentContextId != snapshot.CurrentContextId || !ReferenceEquals(client, getClient()))
            return;

        RemoveCachedRankedMaps(snapshot.CurrentContextId, songHash);
        await guildSaberManager.RefreshCurrentMemberStatsAsync();
        if (version == _selectionVersion && beatmap != null)
            await UpdateSelection(selection.BeatmapKey, beatmap);
    }

    private SongHash? GetSongHash(BeatmapLevel beatmap)
    {
        if (_lastSongHash is { } cached && ReferenceEquals(cached.Level, beatmap)) return cached.Hash;
        // SongCore already indexed loaded custom levels. Older versions and unindexed levels use the hash fallback.
        if (!SongHash.TryParse(_getLoadedLevelHash?.Invoke(beatmap.levelID), out var hash) &&
            !SongHash.TryParse(GetCustomHashMethodVersionAgnostic(beatmap), out hash))
            return null;

        _lastSongHash = (beatmap, hash);
        return hash;
    }

    private void PublishMapSelected(RankedMapEventData eventData)
    {
        _currentMapSelection = eventData;
        OnMapSelected?.Invoke(eventData);
    }

    private async Task<RankedMapWithScores?> FetchRankedMapWithScoresOfPlayer(
        ContextId contextId, PlayerId playerId, SongHash hash, string mode, EDifficulty difficulty)
        => (await FetchRankedMaps(contextId, playerId, hash))
            .FirstOrDefault(x => x.RankedMap.Versions
                .Any(v => v.Difficulty.GameMode == mode && v.Difficulty.Difficulty == difficulty));

    private Task<RankedMapWithScores[]> FetchRankedMaps(ContextId contextId, PlayerId playerId, SongHash hash)
        => cacheStore.GetOrCreateAsync(
            GetRankedMapsCacheKey(getClient(), contextId, playerId, hash), async () => (await getClient()
                    .RankedMaps
                    .GetWithScoresAsync(
                        contextId,
                        playerId,
                        new RankedMapRequests.Filters(Search: hash),
                        new PaginatedRequestOptions<RankedMapRequests.ERankedMapSorter>(Page: 1, PageSize: 8)))
                .TryGetValue(out var mapList) && mapList.TotalCount != 0
                    ? mapList.Data
                    : [], _rankedMapsCacheDuration);

    private static string GetRankedMapsCacheKey(GuildSaberClient client, ContextId contextId, PlayerId playerId,
                                                SongHash hash)
        => $"ranked-maps:{client.HttpClient.BaseAddress}:{contextId.Value}:{playerId}:{hash}";
}