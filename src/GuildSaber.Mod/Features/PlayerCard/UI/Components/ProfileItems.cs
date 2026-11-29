using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CP_SDK.UI.Components;
using CP_SDK.XUI;
using GuildSaber.Mod.Helpers;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuildSaber.Mod.Features.PlayerCard.UI.Components;

internal sealed class PlayerCardProfileItems : XUIVLayout
{
    private const int ItemsPerPage = 6;
    private const float SummaryHeight = 14;
    private const float ItemHeight = 4.5f;
    private const float PagerHeight = 3;
    private readonly List<ItemCell> _cells = [];
    private readonly List<CHOrVLayout> _columns = [];
    private Color _accent;
    private float _columnWidth = 28;
    private bool _hasSummary;
    private ImmutableArray<PlayerCardProfileItem> _items = [];
    private int _page;
    private XUISecondaryButton _pageLeft = null!;
    private XUISecondaryButton _pageRight = null!;
    private XUIHLayout _pager = null!;
    private XUIHLayout _row = null!;
    private XUIText _summary = null!;

    private PlayerCardProfileItems() : base("PlayerCardProfileItems")
    {
        SetPadding(0);
        SetSpacing(0);
        OnReady(Build);
    }

    private float RowHeight
        => _hasSummary ? SummaryHeight : Math.Min(3, (_items.Length + 1) / 2) * (ItemHeight + 0.25f);

    public float Height => RowHeight + (_items.Length > ItemsPerPage ? PagerHeight : 0);
    public float Width => _columnWidth * Math.Min(2, _items.Length) + (_hasSummary ? 22 : 1);

    private sealed class ItemCell : XUIHLayout
    {
        private XUIText _text = null!;

        public ItemCell() : base("PlayerCardProfileItem")
        {
            SetWidth(28);
            SetHeight(ItemHeight);
            SetPadding(0);
            SetSpacing(0);
            OnReady(Build);
        }

        public float Measure(PlayerCardProfileItem item)
            => _text.Element.TMProUGUI.GetPreferredValues(GetText(item)).x;

        public void Render(PlayerCardProfileItem? item, float width)
        {
            SetWidth(width);
            _text.Element.LElement.preferredWidth = width;
            SetActive(item.HasValue);
            if (item is not { } value) return;

            _text.SetText(GetText(value));
        }

        private static string GetText(PlayerCardProfileItem item)
            => $"{item.Name.Replace("<", "<\u200B")}: <b><color=#{ColorUtility.ToHtmlStringRGBA(item.Color)}>"
               + $"{item.Value.Replace("<", "<\u200B")}</color></b>";

        private void Build(CHOrVLayout layout)
        {
            layout.CSizeFitter.horizontalFit = layout.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            layout.LElement.flexibleHeight = 0;
            layout.HOrVLayoutGroup.childForceExpandHeight = false;
            layout.HOrVLayoutGroup.childForceExpandWidth = false;
            layout.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleCenter;

            XUIText.Make(string.Empty)
                .Bind(ref _text)
                .SetFontSize(3.6f)
                .SetFontSizes(2.3f, 3.6f)
                .SetAlign(TextAlignmentOptions.Midline)
                .SetWrapping(false)
                .SetColor(Color.white)
                .SetOverflowMode(TextOverflowModes.Ellipsis)
                .OnReady(x =>
                {
                    x.TMProUGUI.enableAutoSizing = true;
                    x.LElement.minHeight = 0;
                    x.LElement.preferredWidth = 28;
                    x.LElement.preferredHeight = ItemHeight;
                    x.LElement.flexibleWidth = 0;
                })
                .BuildUI(layout.transform);
        }
    }

    public static PlayerCardProfileItems Make() => new();

    public void Render(PlayerCardProgress progress, Color accent)
    {
        _items = progress.Items;
        _accent = accent;
        _hasSummary = progress.CategorySummary.HasValue;
        _columnWidth = _items.Length switch
        {
            0 => 0,
            > ItemsPerPage => 32,
            _ => Mathf.Min(32, _items.Max(_cells[0].Measure) + 2)
        };

        foreach (var column in _columns)
            column.SetWidth(_columnWidth).SetHeight(RowHeight);

        SetWidth(Width);
        SetHeight(Height);
        _row.SetWidth(Width).SetHeight(RowHeight);
        _pager.SetWidth(Width);
        _summary.SetActive(_hasSummary);
        if (progress.CategorySummary is { } summary)
            _summary.SetText(GetSummaryText(summary.Average, summary.Equilibrium)).SetColor(accent);
        RenderPage();
    }

    private static string GetSummaryText(double average, double equilibrium)
    {
        var filledDots = Mathf.Clamp((int)Math.Round(equilibrium / 20), 0, 5);
        var dots = string.Join(" ", Enumerable.Range(0, 5)
            .Select(index => index < filledDots ? "●" : "<color=#FFFFFF40>●</color>"));

        return $"<line-height=80%><b><i>Avg {average:0.##}</i></b>\n"
               + $"<size=84%>{dots}\n({equilibrium:0.##}%)</size></line-height>";
    }

    private void Build(CHOrVLayout layout)
    {
        layout.CSizeFitter.horizontalFit = layout.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        layout.LElement.flexibleHeight = 0;
        layout.HOrVLayoutGroup.childForceExpandHeight = false;
        layout.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleCenter;

        XUIHLayout.Make(
                MakeColumn(),
                XUIText.Make(string.Empty)
                    .Bind(ref _summary)
                    .SetFontSize(3.8f)
                    .SetFontSizes(2.5f, 3.8f)
                    .SetAlign(TextAlignmentOptions.Midline)
                    .SetWrapping(false)
                    .OnReady(x =>
                    {
                        x.TMProUGUI.enableAutoSizing = true;
                        x.LElement.minHeight = 0;
                        x.LElement.preferredWidth = 20;
                        x.LElement.preferredHeight = SummaryHeight;
                        x.LElement.flexibleWidth = 0;
                        x.LElement.flexibleHeight = 0;
                    }),
                MakeColumn())
            .OnReady(x =>
            {
                x.CSizeFitter.horizontalFit = x.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
                x.LElement.flexibleHeight = 0;
                x.HOrVLayoutGroup.childForceExpandHeight = false;
                x.HOrVLayoutGroup.childForceExpandWidth = false;
                x.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleCenter;
            })
            .SetWidth(78)
            .SetHeight(SummaryHeight)
            .SetPadding(0)
            .SetSpacing(1)
            .Bind(ref _row)
            .BuildUI(layout.transform);

        XUIHLayout.Make(
                XUISecondaryButton.Make("<", PageLeft)
                    .Bind(ref _pageLeft).SetColor(Color.white).SetWidth(5).SetHeight(3),
                XUISecondaryButton.Make(">", PageRight)
                    .Bind(ref _pageRight).SetColor(Color.white).SetWidth(5).SetHeight(3))
            .Bind(ref _pager)
            .OnReady(x =>
            {
                x.CSizeFitter.horizontalFit = x.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
                x.LElement.flexibleHeight = 0;
            })
            .SetWidth(78)
            .SetHeight(PagerHeight)
            .SetPadding(0)
            .SetSpacing(16)
            .BuildUI(layout.transform);
    }

    private XUIVLayout MakeColumn()
        => XUIVLayout.Make()
            .OnReady(column =>
            {
                _columns.Add(column);
                column.CSizeFitter.horizontalFit =
                    column.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
                column.LElement.flexibleHeight = 0;
                column.HOrVLayoutGroup.childForceExpandHeight = false;
                column.HOrVLayoutGroup.childAlignment = TextAnchor.MiddleCenter;

                for (var i = 0; i < ItemsPerPage / 2; i++)
                {
                    var item = new ItemCell();
                    item.BuildUI(column.transform);
                    _cells.Add(item);
                }
            })
            .SetWidth(28)
            .SetHeight(SummaryHeight)
            .SetPadding(0)
            .SetSpacing(0.25f);

    private void RenderPage()
    {
        var lastPage = _items.IsEmpty ? 0 : (_items.Length - 1) / ItemsPerPage;
        _page = Mathf.Clamp(_page, 0, lastPage);
        var start = _page * ItemsPerPage;
        _columns[1].gameObject.SetActive(_items.Length - start > 1);
        for (var i = 0; i < _cells.Count; i++)
        {
            // Cells are built by column. Fill them left to right in profile order.
            var index = start + i % (ItemsPerPage / 2) * 2 + i / (ItemsPerPage / 2);
            _cells[i].Render(index < _items.Length ? _items[index] : null, _columnWidth);
        }

        _pager.SetActive(lastPage > 0);
        SetPageButton(_pageLeft, _page > 0);
        SetPageButton(_pageRight, _page < lastPage);
    }

    private void PageLeft()
    {
        _page--;
        RenderPage();
    }

    private void PageRight()
    {
        _page++;
        RenderPage();
    }

    private void SetPageButton(XUISecondaryButton button, bool available)
        => button
            .SetColor(available ? _accent : Color.white.WithAlpha(0.25f))
            .SetInteractable(available);
}