using System;
using CP_SDK.UI.Components;
using CP_SDK.XUI;
using UnityEngine;

namespace GuildSaber.Mod.Features.PlaylistDownloader.UI.Components;

public class LineView : XUIHLayout
{
    private readonly Action<AchievementLineId> _callback;
    private XUISecondaryButton _downloadButton = null!;

    private AchievementLineId _lineId;
    private XUIText _lineNameText = null!;

    protected LineView(Action<AchievementLineId> callback) : base("GuildSaberLineView")
    {
        _callback = callback;

        OnReady(EventReady);
    }

    public static LineView Make(Action<AchievementLineId> callback) => new(callback);

    private void EventReady(CHOrVLayout x)
    {
        x.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleLeft;

        _lineNameText = XUIText.Make(string.Empty);
        _downloadButton = XUISecondaryButton.Make("Download");
        _downloadButton
            .OnClick(DownloadClicked)
            .SetWidth(15)
            .SetHeight(4);

        _downloadButton.BuildUI(x.transform);
        _lineNameText.BuildUI(x.transform);
    }

    public void SetData(AchievementLineId lineId, string name)
    {
        _lineId = lineId;
        _lineNameText.SetText(name);
    }

    public void SetInteractable(bool interactable) => _downloadButton.SetInteractable(interactable);

    private void DownloadClicked()
    {
        _downloadButton.SetInteractable(false);
        _callback(_lineId);
    }
}