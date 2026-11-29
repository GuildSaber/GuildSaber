using CP_SDK.UI.Components;
using CP_SDK.XUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuildSaber.Mod.Features.PlayerCard.UI.Components;

internal sealed class PlayerCardNextCheckpointView : XUIVLayout
{
    private XUIText _balance = null!;
    private XUIText _caption = null!;
    private XUIImage _filled = null!;
    private XUIHLayout _heading = null!;
    private XUIText _prerequisites = null!;
    private XUIText _progress = null!;
    private XUIImage _remaining = null!;
    private XUIHLayout _scale = null!;
    private XUIText _start = null!;
    private XUIText _target = null!;
    private XUIHLayout _track = null!;

    private PlayerCardNextCheckpointView() : base("PlayerCardNextCheckpoint")
    {
        SetPadding(0);
        SetSpacing(0);
        OnReady(Build);
    }

    public float Height { get; private set; }

    public static PlayerCardNextCheckpointView Make() => new();

    public void Render(PlayerCardNextCheckpoint? next, Color accent, float width)
    {
        SetActive(next is not null);
        Height = 0;
        if (next is null) return;

        var contentWidth = width - 8;
        SetWidth(width);
        _heading.SetWidth(contentWidth);
        _balance.SetActive(next is PlayerCardNextCheckpoint.XpBar);
        _scale.SetActive(next is PlayerCardNextCheckpoint.XpBar);
        _track.SetActive(next is PlayerCardNextCheckpoint.XpBar);

        if (next is PlayerCardNextCheckpoint.XpBar { Range: var xp, BalanceName: var balanceName })
        {
            _caption.SetAlign(TextAlignmentOptions.Left);
            var nextHeight = SetLabel(_caption, next.Caption, contentWidth / 2);
            var balanceHeight = SetLabel(_balance, $"{(float)xp.Current:#,0.##} {balanceName}", contentWidth / 2);
            var headingHeight = Mathf.Max(nextHeight, balanceHeight);
            _heading.SetHeight(headingHeight);

            var filledWidth = contentWidth * xp.Fraction;
            _track.SetWidth(contentWidth);
            _filled.SetWidth(filledWidth);
            _remaining.SetWidth(contentWidth - filledWidth);
            _filled.Element.ImageC.color = accent;

            var startHeight = SetLabel(_start, $"{(float)xp.Start:#,0.##}", contentWidth / 4);
            var progressHeight = SetLabel(_progress, $"{xp.Progress:#,0.##} / {xp.Range:#,0.##} XP", contentWidth / 2);
            var targetHeight = SetLabel(_target, $"{(float)xp.Target:#,0.##}", contentWidth / 4);
            var scaleHeight = Mathf.Max(progressHeight, Mathf.Max(startHeight, targetHeight));
            _scale.SetWidth(contentWidth).SetHeight(scaleHeight);
            Height = headingHeight + 1 + scaleHeight;
        }
        else
        {
            _caption.SetAlign(TextAlignmentOptions.Center);
            Height = SetLabel(_caption, next.Caption, contentWidth);
            _heading.SetHeight(Height);
        }

        _prerequisites.SetActive(next.Prerequisites is not null);
        if (next.Prerequisites is { } hint)
            Height += SetLabel(_prerequisites, hint, contentWidth);
        SetHeight(Height);
    }

    private static float SetLabel(XUIText label, string text, float width)
    {
        label.SetText(text);
        label.Element.LElement.preferredWidth = width;
        var height = Mathf.Max(4, label.Element.TMProUGUI.GetPreferredValues(text, width, float.PositiveInfinity).y);
        label.Element.LElement.preferredHeight = height;
        return height;
    }

    private void Build(CHOrVLayout layout)
    {
        ConfigureLayout(layout);
        _caption = MakeLabel(TextAlignmentOptions.Center);
        _balance = MakeLabel(TextAlignmentOptions.Right);
        _heading = XUIHLayout.Make(_caption, _balance).SetPadding(0).SetSpacing(0).OnReady(ConfigureLayout);
        _heading.BuildUI(layout.transform);

        _filled = MakeSegment();
        _remaining = MakeSegment().OnReady(x => x.ImageC.color = Color.gray);
        _track = XUIHLayout.Make(_filled, _remaining).SetHeight(1).SetPadding(0).SetSpacing(0).OnReady(ConfigureLayout);
        _track.BuildUI(layout.transform);

        _start = MakeLabel(TextAlignmentOptions.Left);
        _progress = MakeLabel(TextAlignmentOptions.Center);
        _target = MakeLabel(TextAlignmentOptions.Right);
        _scale = XUIHLayout.Make(_start, _progress, _target).SetPadding(0).SetSpacing(0).OnReady(ConfigureLayout);
        _scale.BuildUI(layout.transform);

        _prerequisites = MakeLabel(TextAlignmentOptions.Center);
        _prerequisites.BuildUI(layout.transform);
    }

    private static void ConfigureLayout(CHOrVLayout layout)
    {
        layout.CSizeFitter.horizontalFit = layout.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        layout.HOrVLayoutGroup.childForceExpandWidth = layout.HOrVLayoutGroup.childForceExpandHeight = false;
        layout.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleCenter;
        layout.LElement.flexibleHeight = 0;
    }

    private static XUIImage MakeSegment() => XUIImage.Make().SetHeight(1).OnReady(x =>
    {
        x.ImageC.preserveAspect = false;
        x.LElement.flexibleWidth = x.LElement.flexibleHeight = 0;
    });

    private static XUIText MakeLabel(TextAlignmentOptions alignment)
    {
        var label = XUIText.Make(string.Empty);
        label.SetFontSize(3).SetAlign(alignment).SetWrapping(true).OnReady(x =>
        {
            x.TMProUGUI.richText = false;
            x.LElement.minHeight = x.LElement.flexibleHeight = x.LElement.flexibleWidth = 0;
        });
        return label;
    }
}