using System;
using BeatSaberMarkupLanguage.FloatingScreen;
using CP_SDK.XUI;
using CP_SDK_BS.UI;
using GuildSaber.Mod.Features.PlayerCard.UI.Components;
using GuildSaber.Mod.Features.PlayerCard.UI.Layouts;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

namespace GuildSaber.Mod.Features.PlayerCard.UI;

public sealed class PlayerCardView : ViewController<PlayerCardView>, IInitializable, IDisposable
{
    private const float MessageWidth = 60;

    [Inject] private readonly PlayerCardGuildPicker _guildPicker = null!;
    [Inject] private readonly PlayerCardResources _resources = null!;
    [Inject(Id = Constants.CardFloatingPanelId)] private readonly FloatingScreen _screen = null!;

    private PlayerCardActionsView _actions = null!;
    private bool _active;
    private Xp? _estimatedPassXp;
    private IPlayerCardLayout _layout = null!;

    private XUIVLayout _loading = null!;
    private XUIVLayout _message = null!;
    private XUIText _messageText = null!;
    private XUISecondaryButton _openWebsite = null!;

    private PlayerCardState? _pendingState;
    private PlayerCardPlayTime.TimeOnlyLite _playTime;
    private bool _ready;
    private bool _showPlayTime;

    public void Dispose()
    {
        _screen.HandleReleased -= OnHandleReleased;
        if (_ready) _layout.Dispose();
    }

    public void Initialize()
    {
        _screen.name = "PlayerCardFloatingScreen";
        _screen.SetRootViewController(this, AnimationType.In);

        _screen.HandleReleased += OnHandleReleased;

        DontDestroyOnLoad(_screen.gameObject);
    }

    public event Action<PlayerCardActionMessage>? ActionRequested;
    public event Action<CardTransform>? TransformChanged;

    public void Render(PlayerCardState state)
    {
        if (!_ready || !_active)
        {
            _pendingState = state;
            return;
        }

        _layout.SetActive(state is PlayerCardState.Ready);
        _actions.SetActive(state is PlayerCardState.Actions);
        _loading.SetActive(state is PlayerCardState.Loading);
        _message.SetActive(state is PlayerCardState.Unavailable);

        switch (state)
        {
            case PlayerCardState.Loading:
                _screen.ScreenSize = new Vector2(50, 20);
                break;
            case PlayerCardState.Unavailable(var reason) unavailable:
                _messageText.SetText(reason);
                _openWebsite.SetActive(unavailable.CanOpenWebsite);
                var messageHeight = _messageText.Element.TMProUGUI
                    .GetPreferredValues(reason, MessageWidth - 4, float.PositiveInfinity).y;
                _messageText.Element.LElement.preferredHeight = messageHeight;
                _screen.ScreenSize = new Vector2(MessageWidth, Mathf.Max(20, messageHeight + 11));
                break;
            case PlayerCardState.Ready(var summary):
                _layout.Render(summary);
                _layout.SetPassPreview(_estimatedPassXp);
                _screen.ScreenSize = _layout.GetSize(summary);
                break;
            case PlayerCardState.Actions(var actions):
                _actions.Render(actions);
                _screen.ScreenSize = PlayerCardActionsView.Size;
                break;
        }
    }

    public void SetEstimatedPassXp(Xp? amount)
    {
        if (_estimatedPassXp == amount) return;

        _estimatedPassXp = amount;
        if (_ready && _active) _layout.SetPassPreview(amount);
    }

    public void RenderTimer(PlayerCardPlayTime.TimeOnlyLite timeOnlyLite)
    {
        _playTime = timeOnlyLite;
        if (_ready && _active && _showPlayTime) _layout.RenderPlayTime(timeOnlyLite);
    }

    public void SetPlayTimeVisible(bool visible)
    {
        _showPlayTime = visible;
        if (_ready) _layout.SetPlayTimeVisible(visible);
    }

    public void SetActive(bool value)
    {
        _active = value;
        _screen.gameObject.SetActive(value);
        if (_ready && value) RenderPending();
    }

    public void SetHandleVisible(bool value) => _screen.ShowHandle = value;

    public void SetTransform(CardTransform value)
    {
        _screen.transform.position = value.Position;
        _screen.transform.rotation = value.Rotation;
    }

    public void MoveToActiveScene()
        => SceneManager.MoveGameObjectToScene(_screen.gameObject, SceneManager.GetActiveScene());

    protected override void OnViewCreation()
    {
        // This is where the layout choice is made.
        _layout = new ClassicPlayerCardLayout(_resources, Send);
        _layout.Build(transform);

        _actions = PlayerCardActionsView.Make(_resources, _guildPicker, Send);
        _actions.BuildUI(transform);

        BuildMessageLayout();
        BuildLoadingLayout();

        ModalContainerRTransform.localScale *= 0.6f;
        _ready = true;

        _layout.SetPlayTimeVisible(_showPlayTime);
        if (_active) RenderPending();
    }

    private void RenderPending()
    {
        if (_showPlayTime) _layout.RenderPlayTime(_playTime);
        if (_pendingState is { } state) Render(state);
        else _layout.SetPassPreview(_estimatedPassXp);
        _pendingState = null;
    }

    private void BuildMessageLayout()
        => XUIVLayout.Make(
                XUIText.Make(string.Empty)
                    .Bind(ref _messageText)
                    .SetColor(new Color(1, 0.5f, 0))
                    .SetAlign(TextAlignmentOptions.Center)
                    .SetWrapping(true)
                    .OnReady(x =>
                    {
                        x.LElement.minHeight = 0;
                        x.LElement.preferredWidth = MessageWidth - 4;
                        x.LElement.flexibleWidth = 0;
                    }),
                XUIHLayout.Make(
                        XUISecondaryButton.Make("Open in browser")
                            .Bind(ref _openWebsite)
                            .SetWidth(30).SetHeight(4)
                            .OnClick(() => Send(new PlayerCardActionMessage.OpenWebsite())),
                        XUISecondaryButton.Make("Retry")
                            .SetWidth(20).SetHeight(4)
                            .OnClick(() => Send(new PlayerCardActionMessage.Retry())))
                    .SetHeight(5)
                    .SetPadding(0)
                    .SetSpacing(2)
                    .OnReady(x =>
                    {
                        x.HOrVLayoutGroup.childForceExpandWidth = false;
                        x.HOrVLayoutGroup.childForceExpandHeight = false;
                        x.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleCenter;
                    }))
            .SetPadding(2)
            .SetSpacing(2)
            .Bind(ref _message)
            .BuildUI(transform);

    private void BuildLoadingLayout()
        => XUIVLayout.Make(XUILoadingIndicator.Make())
            .Bind(ref _loading)
            .BuildUI(transform);

    private void OnHandleReleased(object sender, FloatingScreenHandleEventArgs args)
        => TransformChanged?.Invoke(new CardTransform(args.Position, args.Rotation));

    private void Send(PlayerCardActionMessage actionMessage) => ActionRequested?.Invoke(actionMessage);
}

internal interface IPlayerCardLayout : IDisposable
{
    void Build(Transform parent);
    void Render(PlayerCardReady ready);
    void SetPassPreview(Xp? amount);
    void RenderPlayTime(PlayerCardPlayTime.TimeOnlyLite timeOnlyLite);
    void SetPlayTimeVisible(bool visible);
    void SetActive(bool active);
    Vector2 GetSize(PlayerCardReady ready);
}

public abstract record PlayerCardActionMessage
{
    public sealed record OpenActions : PlayerCardActionMessage;
    public sealed record SelectGuild(GuildId GuildId) : PlayerCardActionMessage;
    public sealed record SelectContext(ContextId ContextId) : PlayerCardActionMessage;
    public sealed record OpenSettings : PlayerCardActionMessage;
    public sealed record OpenPlaylists : PlayerCardActionMessage;
    public sealed record OpenWebsite : PlayerCardActionMessage;
    public sealed record Retry : PlayerCardActionMessage;
}