using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CP_SDK.UI.Components;
using CP_SDK.XUI;
using CP_SDK_BS.UI;
using GuildSaber.CSharpClient.Routes.Guilds.Achievements.Playlists;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Features.PlaylistDownloader.UI.Components;
using GuildSaber.Mod.Helpers;
using SongCore;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistRequests;

namespace GuildSaber.Mod.Features.PlaylistDownloader.UI;

public class PlaylistDownloaderViewController : ViewController<PlaylistDownloaderViewController>
{
    [Inject] private readonly GuildSaberManager _guildSaberManager = null!;
    private readonly List<LineView> _lineViews = [];
    [Inject] private readonly PlaylistDownloader _playlistDownloader = null!;
    private XUISecondaryButton _deleteAllButton = null!;
    private XUISecondaryButton _downloadAllButton = null!;
    private XUIText _guildNameText = null!;
    private CancellationTokenSource? _lineLoad;
    private Line[] _lines = [];

    private XUIVLayout _linesListLayout = null!;
    private ContextId? _loadedContextId;
    private XUITextSegmentedControl _playlistType = null!;
    private XUISlider _rangeDownloadMaxSlider = null!;
    private XUISlider _rangeDownloadMinSlider = null!;
    private XUIToggle _rangeDownloadToggle = null!;
    private XUIText _uniquePlaylistDownloadedText = null!;

    private PlaylistFilter SelectedPlaylistFilter => _playlistType.Element.GetActiveText() switch
    {
        0 => PlaylistFilter.None,
        1 => PlaylistFilter.NoneWithPassedScores,
        2 => PlaylistFilter.NoneWithPassedNorPendingScores,
        _ => throw new ArgumentOutOfRangeException()
    };

    public event Action OnResultsModalClosed = null!;

    protected override void OnViewCreation()
    {
        Templates.FullRectLayoutMainView(
                XUIHLayout.Make(
                    XUIVLayout.Make(
                        XUISecondaryButton.Make("Delete all")
                            .Bind(ref _deleteAllButton)
                            .SetWidth(20)
                            .SetHeight(6)
                            .OnClick(DeleteContextPlaylists)
                    ).SetBackground(true, Color.black.WithAlpha(0.80f)),
                    XUIVLayout.Make(
                            XUIText.Make(string.Empty)
                                .Bind(ref _guildNameText),
                            XUIHLayout.Make(
                                XUIText.Make("Range download:"),
                                XUIToggle.Make()
                                    .OnValueChanged(RangeDownloadToggleChanged)
                                    .Bind(ref _rangeDownloadToggle)
                            ),
                            XUIHLayout.Make(
                                XUIText.Make("First checkpoint:"),
                                XUISlider.Make()
                                    .OnValueChanged(RangeDownloadValueChanged)
                                    .SetInteger(true)
                                    .SetColor(Color.black)
                                    .SetInteractable(false)
                                    .Bind(ref _rangeDownloadMinSlider)
                            ),
                            XUIHLayout.Make(
                                XUIText.Make("Last checkpoint:"),
                                XUISlider.Make()
                                    .OnValueChanged(RangeDownloadValueChanged)
                                    .SetInteger(true)
                                    .SetColor(Color.black)
                                    .SetInteractable(false)
                                    .Bind(ref _rangeDownloadMaxSlider)
                            ),
                            XUITextSegmentedControl.Make("Type", "All", "Hide passed", "Hide passed & pending")
                                .Bind(ref _playlistType)
                                .SetActiveText(0, false)
                                .OnReady(x =>
                                {
                                    x.LElement.preferredWidth = 66;
                                    x.LElement.flexibleWidth = 0;
                                    x.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                                    x.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

                                    foreach (var label in x.GetComponentsInChildren<CText>())
                                    {
                                        var cell = label.transform.parent.GetComponent<LayoutElement>()
                                                   ?? label.transform.parent.gameObject.AddComponent<LayoutElement>();
                                        cell.preferredWidth = label.TMProUGUI.preferredWidth + 4;
                                        label.SetWrapping(false).SetOverflowMode(TextOverflowModes.Ellipsis);
                                        label.TMProUGUI.fontSizeMin = label.TMProUGUI.fontSize * 0.7f;
                                        label.TMProUGUI.fontSizeMax = label.TMProUGUI.fontSize;
                                        label.TMProUGUI.enableAutoSizing = true;
                                    }
                                }),
                            XUISecondaryButton.Make("Download all")
                                .Bind(ref _downloadAllButton)
                                .SetWidth(30)
                                .SetHeight(5)
                                .OnClick(DownloadAllClicked),
                            XUIText.Make(string.Empty)
                                .Bind(ref _uniquePlaylistDownloadedText)
                        )
                        .SetWidth(70)
                        .SetBackground(true, Color.black.WithAlpha(0.8f))
                        .OnReady(x => x.CSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained),
                    XUIVLayout.Make()
                        .SetWidth(48)
                        .SetBackground(true, Color.black.WithAlpha(0.8f))
                        .Bind(ref _linesListLayout)
                        .OnReady(x => x.CSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained)
                ).SetPadding(0))
            .SetSpacing(2)
            .OnReady(x => x.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.MinSize)
            .BuildUI(transform);

        _playlistDownloader.EventUniquePlaylistDownloadCompleted += UniquePlaylistsDownloadFinished;
        _playlistDownloader.EventPlaylistsDownloadCompleted += DownloadFinished;
    }

    protected override async void OnViewActivation()
    {
        _lineLoad?.Cancel();
        _loadedContextId = null;
        _lineViews.ForEach(x => x.SetActive(false));
        SetDownloadControls(false);
        if (_guildSaberManager.State is not GuildSaberRuntimeState.Ready(var snapshot)) return;

        using var load = new CancellationTokenSource();
        _lineLoad = load;
        var contextId = snapshot.CurrentContextId;
        _guildNameText.SetText($"Download or update {snapshot.GuildContextName} playlists");

        try
        {
            var lines = await _playlistDownloader.GetLinesAsync(contextId, load.Token);
            if (load.IsCancellationRequested || _guildSaberManager.State is not
                                                 GuildSaberRuntimeState.Ready(var current)
                                             || current.CurrentContextId != contextId) return;

            _lines = lines;
            var downloadable = lines.Where(line => line.Checkpoints.OfType<Checkpoint.Visible>()
                .Any(x => PlaylistUtilities.HasPlaylist(x.Achievement))).ToArray();
            var lastCheckpoint = downloadable.Select(x => x.Checkpoints.Length).DefaultIfEmpty(1).Max();
            _rangeDownloadMaxSlider.SetMaxValue(lastCheckpoint).SetMinValue(1).SetValue(lastCheckpoint, false);
            _rangeDownloadMinSlider.SetMaxValue(lastCheckpoint).SetMinValue(1).SetValue(1, false);

            for (var i = 0; i < downloadable.Length; i++)
            {
                if (i >= _lineViews.Count)
                {
                    var lineView = LineView.Make(lineId => DownloadClicked(lineId));
                    lineView.BuildUI(_linesListLayout.Element.transform);
                    _lineViews.Add(lineView);
                }

                var line = downloadable[i];
                _lineViews[i].SetData(line.Id, line.Name);
                _lineViews[i].SetActive(true);
            }

            _loadedContextId = contextId;
            SetDownloadControls(!_playlistDownloader.IsDownloading);
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (!load.IsCancellationRequested)
            {
                _deleteAllButton.SetInteractable(true);
                ShowMessageModal($"Failed to load achievement lines:\n{exception.Message}");
            }
        }
        finally
        {
            if (ReferenceEquals(_lineLoad, load))
                _lineLoad = null;
        }
    }

    private void DeleteContextPlaylists()
    {
        if (_guildSaberManager.State is not GuildSaberRuntimeState.Ready(var snapshot))
        {
            ShowMessageModal("GuildSaber is not ready to delete playlists");
            return;
        }

        var contextPlaylistsPath = _playlistDownloader.GetContextPlaylistsPath(snapshot.CurrentGuildExtended.Guild,
            snapshot.CurrentContext);
        if (!Directory.Exists(contextPlaylistsPath))
        {
            ShowMessageModal("Nothing to delete");
            return;
        }

        try
        {
            Directory.Delete(contextPlaylistsPath, true);
        }
        catch (Exception ex)
        {
            ShowMessageModal($"Failed playlists deletion:\n{ex.Message}");
            return;
        }

        ShowMessageModal("Successfully deleted playlists", TaskFinished);
    }

    private void RangeDownloadToggleChanged(bool value)
    {
        _rangeDownloadMinSlider.SetInteractable(value);
        _rangeDownloadMaxSlider.SetInteractable(value);
    }

    private void RangeDownloadValueChanged(float _)
    {
        var minValue = _rangeDownloadMinSlider.Element.GetValue();
        var maxValue = _rangeDownloadMaxSlider.Element.GetValue();

        if (minValue <= maxValue + Mathf.Epsilon) return;

        _rangeDownloadMinSlider.SetValue(maxValue, false);
        _rangeDownloadMaxSlider.SetValue(minValue, false);
    }

    private void UniquePlaylistsDownloadFinished(string groupName, string achievementName, bool success)
        => _uniquePlaylistDownloadedText.SetText(success
            ? $"{groupName}: {achievementName} successfully downloaded"
            : $"{groupName}: {achievementName} failed");

    private void DownloadFinished(int successCount, int failCount)
    {
        var message = (successCount, failCount) switch
        {
            (successCount: 0, failCount: 0) => "There was nothing to download",
            (successCount: 0, _) => $"Failed to download {failCount} playlist{(failCount == 1 ? "" : "s")}",
            (_, failCount: 0) => $"Successfully downloaded {successCount} playlist{(successCount == 1 ? "" : "s")}",
            _ => $"Successfully downloaded {successCount} playlist{(successCount == 1 ? "" : "s")}\n" +
                 $"Failed to download {failCount} playlist{(failCount == 1 ? "" : "s")}"
        };

        SetDownloadControls(_loadedContextId is not null);

        ShowMessageModal(message, TaskFinished);
    }

    private void DownloadAllClicked() => DownloadClicked(null);

    private void DownloadClicked(AchievementLineId? lineId)
    {
        if (_loadedContextId is not { } contextId) return;

        var useRange = _rangeDownloadToggle.Element.GetValue();
        Download(_playlistDownloader.DownloadPlaylistsAsync(contextId, _lines, SelectedPlaylistFilter, lineId,
            useRange ? (int)_rangeDownloadMinSlider.Element.GetValue() : 1,
            useRange ? (int)_rangeDownloadMaxSlider.Element.GetValue() : null));
    }

    private async void Download(Task task)
    {
        SetDownloadControls(false);
        try
        {
            await task;
        }
        catch (Exception exception)
        {
            SetDownloadControls(true);
            ShowMessageModal($"Failed to download playlists:\n{exception.Message}");
        }
    }

    private void SetDownloadControls(bool interactable)
    {
        _downloadAllButton.SetInteractable(interactable);
        _lineViews.ForEach(x => x.SetInteractable(interactable));
        _deleteAllButton.SetInteractable(interactable);
    }

    private void TaskFinished()
    {
        Loader.Instance.RefreshLevelPacks();
        Loader.Instance.RefreshSongs();

        OnResultsModalClosed.Invoke();
    }
}