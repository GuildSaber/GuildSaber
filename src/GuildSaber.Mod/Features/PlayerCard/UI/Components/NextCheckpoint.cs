using System;
using System.Globalization;
using CP_SDK.UI.Components;
using CP_SDK.XUI;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.Mod.Features.RankedMap;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuildSaber.Mod.Features.PlayerCard.UI.Components;

internal sealed class PlayerCardNextCheckpointView : XUIVLayout
{
    private const float TrackHeight = 2;
    private readonly Material _borderMaterial;
    private XUIText _balance = null!;
    private XUIText _caption = null!;
    private XUIImage _filled = null!;
    private XUIHLayout _gains = null!;
    private XUIHLayout _heading = null!;
    private XUIImage _latestFill = null!;
    private XUIText _latestGain = null!;
    private XUIImage _passPreview = null!;
    private XUIText _prerequisites = null!;
    private XUIText _progress = null!;
    private CheckpointXpRange? _range;
    private XUIImage _remaining = null!;
    private XUIHLayout _scale = null!;
    private XUIText _sessionGain = null!;
    private XUIImage _sessionStartMarker = null!;
    private XUIText _start = null!;
    private XUIText _target = null!;
    private XUIHLayout _track = null!;

    private PlayerCardNextCheckpointView(Material borderMaterial) : base("PlayerCardNextCheckpoint")
    {
        _borderMaterial = borderMaterial;
        SetPadding(0);
        SetSpacing(0);
        OnReady(Build);
    }

    public float Height { get; private set; }

    public static PlayerCardNextCheckpointView Make(Material borderMaterial) => new(borderMaterial);

    public void Render(PlayerCardNextCheckpoint? next, Color accent, Color gold, float width)
    {
        _range = (next as PlayerCardNextCheckpoint.XpBar)?.Range;
        SetActive(next is not null);
        Height = 0;
        if (next is null) return;

        var contentWidth = width - 8;
        SetWidth(width);
        _heading.SetWidth(contentWidth);
        _balance.SetActive(next is PlayerCardNextCheckpoint.XpBar);
        _scale.SetActive(next is PlayerCardNextCheckpoint.XpBar);
        _track.SetActive(next is PlayerCardNextCheckpoint.XpBar);

        if (next is PlayerCardNextCheckpoint.XpBar bar)
        {
            var xp = bar.Range;
            var change = bar.Change;
            _caption.SetAlign(TextAlignmentOptions.Left);
            var nextHeight = SetLabel(_caption, next.Caption, contentWidth / 2);
            var balanceHeight = SetLabel(_balance, $"{(float)xp.Current:#,0.##} {bar.BalanceName}", contentWidth / 2);
            var headingHeight = Mathf.Max(nextHeight, balanceHeight);
            _heading.SetHeight(headingHeight);

            var (filled, latest, sessionStart) = change.GetFill(xp);
            _track.SetWidth(contentWidth);
            _filled.SetWidth(contentWidth * filled).SetColor(accent);
            _latestFill.SetWidth(contentWidth * latest);
            _remaining.SetWidth(contentWidth * (1 - xp.Fraction));
            _sessionStartMarker.SetActive(sessionStart.HasValue);
            if (sessionStart is { } position)
            {
                _sessionStartMarker.SetColor(gold);
                var marker = _sessionStartMarker.Element.RTransform;
                marker.anchorMin = marker.anchorMax = new Vector2(position, 0.5f);
                marker.anchoredPosition = Vector2.zero;
            }

            var startHeight = SetLabel(_start, $"{(float)xp.Start:#,0.##}", contentWidth / 4);
            var progressHeight = SetLabel(_progress, $"{xp.Progress:#,0.##} / {xp.Range:#,0.##} XP", contentWidth / 2);
            var targetHeight = SetLabel(_target, $"{(float)xp.Target:#,0.##}", contentWidth / 4);
            var scaleHeight = Mathf.Max(progressHeight, Mathf.Max(startHeight, targetHeight));
            _scale.SetWidth(contentWidth).SetHeight(scaleHeight);
            Height = headingHeight + TrackHeight + scaleHeight;

            var hasLatest = change.Latest > 0;
            var showGains = change.Session != 0 || hasLatest;
            _gains.SetActive(showGains);
            if (showGains)
            {
                _sessionGain.SetColor(gold);
                var gainHeight = SetLabel(_sessionGain, $"Session {FormatChange(change.Session)} XP",
                    hasLatest ? contentWidth / 2 : contentWidth);
                _latestGain.SetActive(hasLatest);
                if (hasLatest)
                    gainHeight = Mathf.Max(gainHeight,
                        SetLabel(_latestGain, $"Latest {FormatChange(change.Latest)} XP", contentWidth / 2));
                _gains.SetWidth(contentWidth).SetHeight(gainHeight);
                Height += gainHeight;
            }
        }
        else
        {
            _gains.SetActive(false);
            _caption.SetAlign(TextAlignmentOptions.Center);
            Height = SetLabel(_caption, next.Caption, contentWidth);
            _heading.SetHeight(Height);
        }

        _prerequisites.SetActive(next.Prerequisites is not null);
        if (next.Prerequisites is { } hint)
            Height += SetLabel(_prerequisites, hint, contentWidth);
        SetHeight(Height);
    }

    public void SetPassPreview(Xp? amount)
    {
        if (_range is not { } xp || amount is not { } gain)
        {
            _passPreview.SetActive(false);
            return;
        }

        var end = (float)Math.Clamp(((double)(xp.Current - xp.Start) + gain) / xp.Range, 0, 1);
        _passPreview.SetActive(end > xp.Fraction);
        var preview = _passPreview.Element.RTransform;
        preview.anchorMin = new Vector2(xp.Fraction, 0.35f);
        preview.anchorMax = new Vector2(end, 0.65f);
    }

    private static string FormatChange(double change) => change switch
    {
        > 0 and < 0.01 => "+<0.01",
        < 0 and > -0.01 => "−<0.01",
        _ => change.ToString("+#,0.##;-#,0.##;0", CultureInfo.CurrentCulture)
    };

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
        _latestFill = MakeSegment().SetColor(Color.white);
        _remaining = MakeSegment().SetColor(Color.gray);
        _passPreview = MakeSegment().SetColor(PassXpDisplay.Color).SetActive(false).OnReady(x =>
        {
            x.LElement.ignoreLayout = true;
            x.RTransform.offsetMin = x.RTransform.offsetMax = Vector2.zero;
        });
        _sessionStartMarker = MakeSegment().OnReady(x =>
        {
            x.LElement.ignoreLayout = true;
            x.RTransform.sizeDelta = new Vector2(0.5f, TrackHeight);
        });
        _track = XUIHLayout.Make(_filled, _latestFill, _remaining, _passPreview, _sessionStartMarker)
            .SetHeight(TrackHeight).SetPadding(0).SetSpacing(0).OnReady(ConfigureLayout);
        _track.BuildUI(layout.transform);
        _filled.Element.ImageC.material = _latestFill.Element.ImageC.material = _borderMaterial;

        _start = MakeLabel(TextAlignmentOptions.Left);
        _progress = MakeLabel(TextAlignmentOptions.Center);
        _target = MakeLabel(TextAlignmentOptions.Right);
        _scale = XUIHLayout.Make(_start, _progress, _target).SetPadding(0).SetSpacing(0).OnReady(ConfigureLayout);
        _scale.BuildUI(layout.transform);

        _sessionGain = MakeLabel(TextAlignmentOptions.Left);
        _latestGain = MakeLabel(TextAlignmentOptions.Right);
        _latestGain.SetColor(Color.white);
        _gains = XUIHLayout.Make(_sessionGain, _latestGain).SetPadding(0).SetSpacing(0).OnReady(ConfigureLayout);
        _gains.BuildUI(layout.transform);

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
        // The default background sprite fades at the edges, leaving a seam between adjacent segments.
        x.ImageC.sprite = null;
        x.ImageC.raycastTarget = false;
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