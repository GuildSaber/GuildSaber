using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CP_SDK_BS.Game;
using GuildSaber.Common.Helpers;
using GuildSaber.CSharpClient;
using GuildSaber.Mod.Features.GuildSaber;
using GuildSaber.Mod.Features.GuildSaber.Caching;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Features.PlayerCard.UI;
using GuildSaber.Mod.Features.PlayerCard.UI.Components;
using GuildSaber.Mod.Features.PlaylistDownloader.UI;
using GuildSaber.Mod.Features.RankedMap;
using UnityEngine;
using Zenject;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;
using static GuildSaber.Api.Features.Players.Http.PlayerResponses;

namespace GuildSaber.Mod.Features.PlayerCard;

public sealed class PlayerCardManager(
    GuildSaberManager guildSaberManager,
    RankedMapManager rankedMapManager,
    Func<GuildSaberClient> getClient,
    GuildAssetCache assetCache,
    GuildSaberConfig config,
    PlayerCardView view,
    PlayerCardSettings settings,
    PlaylistDownloaderCoordinator playlistDownloader,
    PlayerCardPlayTime playTime,
    Logger logger
) : IInitializable, IDisposable
{
    private static readonly GuildId _challengeSaber = new(1);
    private static readonly ContextId _challengeSaberGeneral = new(1);
    private static readonly AchievementId _challengeSaberLevel30 = new(30);

    private CancellationTokenSource? _level30Check;
    private PlayerCardPlacement _placement;
    private bool _renderOnShow;
    private PlayerCardSession? _session;

    private bool IsVisible => config.PlayerCard.Enabled
                              && _placement is PlayerCardPlacement.Menu or PlayerCardPlacement.GameplayPaused;

    private enum PlayerCardPage
    {
        Ready,
        Actions
    }

    private sealed record PlayerCardSession(
        GuildSaberSnapshot Snapshot,
        PlayerCardPage Page,
        Texture2D? Avatar,
        Texture2D? GuildIcon,
        ImmutableDictionary<GuildId, Texture2D> GuildIcons
    )
    {
        public bool HasEarnedLevel30 { get; init; }

        public bool HasProfileAccess => Snapshot.PlayerExtended.Player is
            { IsManager: true } or { PlayerSubscriptionInfo.Tier: >= ESubscriptionTier.Tier1 };

        public bool CanCustomize => HasProfileAccess || HasEarnedLevel30;
    }

    public void Initialize()
    {
        config.PlayerCard.Migrate();

        guildSaberManager.StateChanged += OnRuntimeStateChanged;
        rankedMapManager.SelectionChanged += OnMapSelected;
        view.ActionRequested += OnActionRequested;
        view.TransformChanged += OnTransformChanged;
        settings.Shown += OnSettingsShown;
        settings.SettingsChanged += OnSettingsChanged;
        playTime.OnTimeUpdate += view.RenderTimer;
        playTime.OnSessionReset += OnSessionReset;

        Logic.OnSceneChange += OnSceneChanged;

        view.SetHandleVisible(config.PlayerCard.ShowHandle);
        view.RenderTimer(playTime.Current);

        OnSceneChanged(Logic.ActiveScene);
        OnRuntimeStateChanged(guildSaberManager.State);
    }

    public void Dispose()
    {
        ResetLevel30Check();
        _session = null;

        guildSaberManager.StateChanged -= OnRuntimeStateChanged;
        rankedMapManager.SelectionChanged -= OnMapSelected;
        view.ActionRequested -= OnActionRequested;
        view.TransformChanged -= OnTransformChanged;
        settings.Shown -= OnSettingsShown;
        settings.SettingsChanged -= OnSettingsChanged;
        playTime.OnTimeUpdate -= view.RenderTimer;
        playTime.OnSessionReset -= OnSessionReset;

        Logic.OnSceneChange -= OnSceneChanged;
    }

    private void OnRuntimeStateChanged(GuildSaberRuntimeState state)
    {
        ResetLevel30Check();
        _renderOnShow = false;
        var previous = _session;
        _session = null;
        switch (state)
        {
            case GuildSaberRuntimeState.Loading:
                view.Render(new PlayerCardState.Loading());
                break;
            case GuildSaberRuntimeState.AccountRequired:
                view.Render(new PlayerCardState.Unavailable(
                    "Create or link your GuildSaber account to use the player card."));
                break;
            case GuildSaberRuntimeState.NoGuilds:
                view.Render(new PlayerCardState.Unavailable(
                    "You have not joined a guild yet. Join one on GuildSaber, then retry."));
                break;
            case GuildSaberRuntimeState.Failed(var message):
                logger.Warn($"GuildSaber runtime error: {message}");
                view.Render(new PlayerCardState.Unavailable(message) { CanOpenWebsite = config.Server is not null });
                break;
            case GuildSaberRuntimeState.Ready(var snapshot):
                playTime.Observe(snapshot);
                _session = previous is null
                    ? new PlayerCardSession(snapshot, PlayerCardPage.Ready, null, null,
                        ImmutableDictionary<GuildId, Texture2D>.Empty)
                    : previous with
                    {
                        Snapshot = snapshot,
                        Avatar = previous.Snapshot.PlayerExtended.Player.PlayerInfo.AvatarUrl ==
                                 snapshot.PlayerExtended.Player.PlayerInfo.AvatarUrl
                            ? previous.Avatar
                            : null
                    };
                view.SetEstimatedPassXp(GetEstimatedPassXp(rankedMapManager.CurrentSelection, snapshot));
                SetPageAndRender(_session.Page);
                if (settings.IsShown || IsVisible
                    && config.PlayerCard.ColorMode != PlayerCardColorMode.Automatic)
                    _ = CheckLevel30Async();
                break;
        }

        RenderSettings();
    }

    private void OnMapSelected(RankedMapEventData? selection)
        => view.SetEstimatedPassXp(GetEstimatedPassXp(selection, _session?.Snapshot));

    private static Xp? GetEstimatedPassXp(RankedMapEventData? selection, GuildSaberSnapshot? current)
    {
        if (current?.AchievementProgress.MainLine?.Next is not CheckpointProgress.Visible
            {
                Requirement: RequirementProgress.XpThreshold threshold
            })
            return null;

        if (selection is not { Snapshot: { } snapshot, RankedMapWithScores: { EstimatedPassXp: { } total } map }
            || snapshot.PlayerId != current.PlayerId || snapshot.CurrentContextId != current.CurrentContextId)
            return null;

        if (threshold.RequiredXpCategoryId is not { } category) return total;
        if (!map.RankedMap.CategoryIds.Contains(category)) return null;

        double gain = 0;
        foreach (var achievement in map.RankedMap.Achievements)
            if (achievement.Requirement is Requirement.Pass { PerPassXp: { } reward } pass
                && pass.CategoryFilter switch
                {
                    null or CategoryFilter.AllMaps or CategoryFilter.AnyTagged => true,
                    CategoryFilter.AnySelected any => any.CategoryIds.Contains(category),
                    CategoryFilter.AllSelected all => all.CategoryIds.Contains(category),
                    _ => false
                })
                gain += reward;

        return gain > 0 ? Xp.CreateUnsafe((float)Math.Min(gain, Xp.MaxValue)) : null;
    }

    private void OnActionRequested(PlayerCardActionMessage actionMessage)
    {
        switch (actionMessage)
        {
            case PlayerCardActionMessage.OpenActions:
                SetPageAndRender(PlayerCardPage.Actions);
                break;
            case PlayerCardActionMessage.SelectGuild(var guildId):
                SelectGuild(guildId);
                break;
            case PlayerCardActionMessage.SelectContext(var contextId) when _session is { } session:
                Observe(
                    guildSaberManager.SelectGuildAsync(
                        session.Snapshot.CurrentGuildExtended.Guild.Id,
                        contextId),
                    "selecting a guild context");
                break;
            case PlayerCardActionMessage.OpenSettings:
                settings.Present();
                SetPageAndRender(PlayerCardPage.Ready);
                break;
            case PlayerCardActionMessage.OpenPlaylists when _session is not null:
                playlistDownloader.Present();
                SetPageAndRender(PlayerCardPage.Ready);
                break;
            case PlayerCardActionMessage.OpenWebsite:
                OpenWebsite();
                break;
            case PlayerCardActionMessage.Retry:
                Observe(guildSaberManager.ReInitializeAsync(), "retrying the player card");
                break;
        }
    }

    private void OnSettingsChanged(PlayerCardSettingsMessage message)
    {
        switch (message)
        {
            case PlayerCardSettingsMessage.SetEnabled(var value):
                config.PlayerCard.Enabled = value;
                ApplyVisibility();
                return;
            case PlayerCardSettingsMessage.SetShowOrderedAchievements(var value):
                config.PlayerCard.ShowOrderedAchievements = value;
                break;
            case PlayerCardSettingsMessage.SetShowHandle(var value):
                config.PlayerCard.ShowHandle = value;
                view.SetHandleVisible(value);
                break;
            case PlayerCardSettingsMessage.SetColorMode(var value):
                config.PlayerCard.SetColorMode(value);

                /* Changing the color mode changes the settings layout, so we must rerender its layout.
                 * Could have been at the end of this function, but not desirable since changing colors would spam rerenders. */
                RenderSettings();
                break;
            case PlayerCardSettingsMessage.SetMainColor(var value):
                config.PlayerCard.ColorSettings.MainCardColor = value;
                break;
            case PlayerCardSettingsMessage.SetGradientStart(var value):
                config.PlayerCard.ColorSettings.GradientColor0 = value;
                break;
            case PlayerCardSettingsMessage.SetGradientEnd(var value):
                config.PlayerCard.ColorSettings.GradientColor1 = value;
                break;
            case PlayerCardSettingsMessage.ResetTimer:
                playTime.Reset();
                return;
            case PlayerCardSettingsMessage.ResetMenuPosition:
                config.PlayerCard.Transforms.Menu = new PlayerCardConfig().Transforms.Menu;
                if (_placement == PlayerCardPlacement.Menu) view.SetTransform(config.PlayerCard.Transforms.Menu);
                break;
            case PlayerCardSettingsMessage.ResetGameplayPosition:
                config.PlayerCard.Transforms.InSong = new PlayerCardConfig().Transforms.InSong;
                if (_placement is PlayerCardPlacement.GameplayRunning or PlayerCardPlacement.GameplayPaused)
                    view.SetTransform(config.PlayerCard.Transforms.InSong);
                break;
        }

        if (_session is { } session)
            Render(session);
    }

    private void SetPageAndRender(PlayerCardPage page)
    {
        if (_session is not { } session)
            return;

        session = session with { Page = page };
        _session = session;

        Render(session);
        if (_renderOnShow) return;

        switch (page)
        {
            case PlayerCardPage.Ready when session.Avatar is null || session.GuildIcon is null:
                Observe(LoadReadyAssets(session), "loading the player card images");
                break;
            case PlayerCardPage.Actions when session.GuildIcons.IsEmpty:
                Observe(LoadGuildIcons(session), "loading guild icons");
                break;
        }
    }

    private void Render(PlayerCardSession session)
    {
        _renderOnShow = !IsVisible;
        if (_renderOnShow) return;

        view.Render(session.Page switch
        {
            PlayerCardPage.Ready => new PlayerCardState.Ready(PlayerCardReady.Create(
                snapshot: session.Snapshot,
                config: config.PlayerCard,
                avatar: session.Avatar,
                guildIcon: session.GuildIcon,
                canCustomize: session.CanCustomize,
                xpChange: playTime.XpChange)),
            PlayerCardPage.Actions => new PlayerCardState.Actions(PlayerCardActionData.Create(
                snapshot: session.Snapshot,
                guildIcons: session.GuildIcons)),
            _ => throw new ArgumentOutOfRangeException()
        });
    }

    public void SetPaused(bool paused)
    {
        if (Logic.ActiveScene != Logic.ESceneType.Playing)
            return;

        _placement = paused ? PlayerCardPlacement.GameplayPaused : PlayerCardPlacement.GameplayRunning;
        ApplyVisibility();
    }

    private async Task LoadGuildIcons(PlayerCardSession session)
    {
        var icons = await Task.WhenAll(session.Snapshot.AvailableGuilds
            .Select(async guild => (
                guild.Guild.Id,
                Icon: await assetCache.GetOrFetchRoundedGuildIcon(guild.Guild.Id)))
        );

        if (!ReferenceEquals(session, _session))
            return;

        session = session with
        {
            GuildIcons = icons
                .Where(x => x.Icon != null)
                .ToImmutableDictionary(x => x.Id, x => x.Icon!)
        };

        _session = session;
        Render(session);
    }

    private async Task LoadReadyAssets(PlayerCardSession session)
    {
        var snapshot = session.Snapshot;
        var (avatar, guildIcon) = await (
                assetCache.GetOrFetchPlayerAvatar(
                    snapshot.PlayerId,
                    snapshot.PlayerExtended.Player.PlayerInfo.AvatarUrl),
                assetCache.GetOrFetchRoundedGuildIcon(snapshot.CurrentGuildExtended.Guild.Id))
            .WhenAll();

        if (!ReferenceEquals(session, _session)) return;

        session = session with
        {
            Avatar = avatar,
            GuildIcon = guildIcon
        };
        _session = session;
        Render(session);
    }

    private void OnSettingsShown()
    {
        RenderSettings();
        _ = CheckLevel30Async();
    }

    private void RenderSettings()
    {
        if (settings.IsShown)
            settings.Render(PlayerCardSettingsState.Create(config.PlayerCard, _session?.CanCustomize == true));
    }

    private async Task CheckLevel30Async()
    {
        if (_level30Check is not null || _session is not { HasProfileAccess: false } session
                                      || !session.Snapshot.AvailableGuilds.Any(guild
                                          => guild.Guild.Id == _challengeSaber
                                             && guild.Contexts.Any(context
                                                 => context.Id == _challengeSaberGeneral)))
            return;

        var check = _level30Check = new CancellationTokenSource();
        try
        {
            var result = await getClient().AchievementStats.GetAchievementAsync(
                _challengeSaberGeneral, session.Snapshot.PlayerId, _challengeSaberLevel30, check.Token);
            if (check.IsCancellationRequested || _session is not { } current) return;
            if (!result.TryGetValue(out var checkpoint, out var error))
            {
                logger.Warn(error);
                ResetLevel30Check();
                return;
            }

            var earned = checkpoint?.IsEarned == true;
            if (current.HasEarnedLevel30 == earned) return;
            _session = current with { HasEarnedLevel30 = earned };
            SetPageAndRender(_session.Page);
            RenderSettings();
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (check.IsCancellationRequested) return;
            logger.Warn($"Failed to check Challenge Saber level 30: {exception.Message}");
            ResetLevel30Check();
        }
    }

    private void ResetLevel30Check()
    {
        _level30Check?.Cancel();
        _level30Check?.Dispose();
        _level30Check = null;
    }

    private void SelectGuild(GuildId guildId)
    {
        if (_session is null) return;

        if (rankedMapManager.CurrentSelection is { Snapshot: { } snapshot, SongHash: { } hash }
            && snapshot.CurrentGuildExtended.Guild.Id == guildId)
            rankedMapManager.RemoveCachedRankedMaps(snapshot.CurrentContextId, hash);

        Observe(guildSaberManager.SelectGuildAsync(guildId), "selecting a guild");
    }

    private void OnSessionReset()
    {
        if (_session is { } session) Render(session);
    }

    private void OnSceneChanged(Logic.ESceneType scene)
    {
        _placement = scene switch
        {
            Logic.ESceneType.Menu => PlayerCardPlacement.Menu,
            Logic.ESceneType.Playing => PlayerCardPlacement.GameplayRunning,
            _ => PlayerCardPlacement.Inactive
        };

        switch (_placement)
        {
            case PlayerCardPlacement.Menu:
                view.SetTransform(config.PlayerCard.Transforms.Menu);
                break;
            case PlayerCardPlacement.GameplayRunning:
                view.SetTransform(config.PlayerCard.Transforms.InSong);
                break;
        }

        view.SetPlayTimeVisible(_placement == PlayerCardPlacement.Menu);
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        view.SetActive(IsVisible);
        if (!IsVisible || _session is not { } session) return;

        if (_renderOnShow) SetPageAndRender(session.Page);
        if (config.PlayerCard.ColorMode != PlayerCardColorMode.Automatic)
            _ = CheckLevel30Async();
    }

    private void OnTransformChanged(CardTransform transform)
    {
        switch (_placement)
        {
            case PlayerCardPlacement.Menu:
                config.PlayerCard.Transforms.Menu = transform;
                break;
            case PlayerCardPlacement.GameplayRunning or PlayerCardPlacement.GameplayPaused:
                config.PlayerCard.Transforms.InSong = transform;
                break;
        }
    }

    private void OpenWebsite()
    {
        try
        {
            if (config.Server is { } server) Process.Start(server.WebsiteUri.AbsoluteUri);
        }
        catch (Exception exception)
        {
            logger.Error($"Failed to open the GuildSaber website: {exception}");
        }
    }

    private void Observe(Task task, string operation) => _ = ObserveAsync(task, operation);

    private async Task ObserveAsync(Task task, string operation)
    {
        try
        {
            await task;
        }
        catch (Exception exception)
        {
            logger.Error($"Error while {operation}: {exception}");
        }
    }
}