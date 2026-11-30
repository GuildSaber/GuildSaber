using System;
using System.Linq;
using System.Threading.Tasks;
using CP_SDK.XUI;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Mod.Features.GuildSaber;
using GuildSaber.Mod.Features.GuildSaber.Caching;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Features.RankedMap;
using GuildSaber.Mod.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;
using Object = UnityEngine.Object;
using static GuildSaber.Api.Features.RankedScores.Http.RankedScoreResponses.RankedScore;

namespace GuildSaber.Mod.Features.MenuTweaks.RankedMapStats;

/// <summary>
/// Displays a map's ranked stats if ranked (categories, difficulty star, and whether the player passed it).
/// </summary>
public class RankedMapStats(
    [Inject(Id = ResourceMap.GsWhiteLogo)] Texture2D placeHolderIcon,
    [Inject(Id = ResourceMap.CheckMark)] Texture2D checkMarkTexture,
    [Inject(Id = ResourceMap.DenyMark)] Texture2D denyMarkTexture,
    [Inject(Id = ResourceMap.QuestionMark)] Texture2D questionMarkTexture,
    [Inject(Id = ResourceMap.CheckShield)] Texture2D checkShieldTexture,
    [Inject(Id = ResourceMap.DenyShield)] Texture2D denyShieldTexture,
    [Inject(Id = ResourceMap.ConfirmationRequiredShield)] Texture2D confirmationRequiredShieldTexture,
    GuildSaberConfig config,
    GuildAssetCache assetCache,
    RankedMapManager rankedMapManager,
    StandardLevelDetailView standardLevelDetailView,
    Logger logger
) : XUIVLayout("MapRankedStats"), IInitializable, IDisposable
{
    private XUIImage _categoryIcon = null!;
    private Sprite? _categorySprite;
    private XUIText _difficultyStar = null!;
    private XUIText _estimatedPassXp = null!;
    private XUIImage _guildIcon = null!;
    private Sprite? _guildSprite;
    private XUIText _mapCategories = null!;
    private Sprite? _markSprite;
    private int _renderVersion;
    private XUIImage _whiteMarkImage = null!;

    public void Initialize()
    {
        logger.Info("Preparing UI");
        rankedMapManager.SelectionChanged += OnMapSelected;

        OnReady(element =>
        {
            XUIHLayout.Make(
                    XUIImage.Make()
                        .Bind(ref _guildIcon)
                        .SetActive(false)
                        .SetHeight(6)
                        .SetWidth(6),
                    XUIText.Make(string.Empty)
                        .Bind(ref _difficultyStar)
                        .SetFontSize(5)
                        .SetAlpha(0.55f))
                .SetSpacing(2)
                .SetPadding(0)
                .BuildUI(element.transform);

            XUIImage.Make().Bind(ref _whiteMarkImage)
                .SetWidth(3)
                .SetHeight(3)
                .OnReady(x => x.LElement.flexibleWidth = x.LElement.flexibleHeight = 0)
                .SetActive(false)
                .BuildUI(element.transform);

            XUIText.Make(string.Empty)
                .Bind(ref _mapCategories)
                .SetFontSize(4)
                .SetAlign(TextAlignmentOptions.Center)
                .SetAlpha(0.55f)
                .SetActive(false)
                .BuildUI(element.transform);
            XUIImage.Make()
                .Bind(ref _categoryIcon)
                .SetActive(false)
                .SetHeight(8)
                .SetWidth(8)
                .BuildUI(element.transform);

            XUIText.Make(string.Empty)
                .Bind(ref _estimatedPassXp)
                .SetFontSize(3.4f)
                .SetAlign(TextAlignmentOptions.Center)
                .SetColor(PassXpDisplay.Color)
                .SetWrapping(false)
                .SetActive(false)
                .BuildUI(element.transform);

            element.SetSpacing(1);
            element.VLayoutGroup.childAlignment = TextAnchor.MiddleCenter;
            element.VLayoutGroup.childForceExpandWidth = element.VLayoutGroup.childForceExpandHeight = false;
            element.CSizeFitter.horizontalFit =
                element.CSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Move the ranked stats UI to the right of the levelParamsPanel.
            RTransform.offsetMin = new Vector2(80, -5);

            RTransform.gameObject.AddComponent<RankedMapStatsCloneGuard>().MarkAsOriginal();
        });

        BuildUI(standardLevelDetailView._levelParamsPanel.transform);
        Refresh();
        logger.Info("UI created and attached to levelParamsPanel");
    }

    public void Dispose()
    {
        _renderVersion++;
        logger.Info("Disposing..");
        rankedMapManager.SelectionChanged -= OnMapSelected;
        Object.Destroy(_guildSprite);
        Object.Destroy(_categorySprite);
        Object.Destroy(_markSprite);
    }

    public void Refresh() => OnMapSelected(rankedMapManager.CurrentSelection);

    private void OnMapSelected(RankedMapEventData? eventData) => _ = RenderAsync(eventData, ++_renderVersion);

    private async Task RenderAsync(RankedMapEventData? eventData, int version)
    {
        try
        {
            if (!config.RankedMapStats.Enabled
                || eventData is not { RankedMapWithScores: { } rankedMap, Snapshot: { } snapshot })
            {
                SetActive(false);
                return;
            }

            var update = UpdateUI(rankedMap, snapshot, version);
            if (!update.IsCompleted) SetActive(false);
            await update;
        }
        catch (Exception exception)
        {
            if (version != _renderVersion) return;
            SetActive(false);
            logger.Error(exception);
        }
    }

    private async Task UpdateUI(
        RankedMapResponses.RankedMapWithScores rankedMapWithScoresOfPlayer,
        GuildSaberSnapshot snapshot,
        int version)
    {
        var (rankedMap, rankedScores) = rankedMapWithScoresOfPlayer;

        var guildIcon = await assetCache.GetOrFetchRoundedGuildIcon(snapshot.CurrentGuildExtended.Guild.Id)
                        ?? placeHolderIcon;

        if (version != _renderVersion) return;
        if (rankedMap.CategoryIds.Length == 0)
        {
            _categoryIcon.SetActive(false);
            _mapCategories.SetActive(false);
        }
        else
        {
            var categories = snapshot.CurrentGuildExtended.Categories
                .Where(x => rankedMap.CategoryIds.Contains(x.Id)).ToArray();

            var hasCategoryIcon = false;
            if (categories.Length == 1)
            {
                var categoryIcon = await assetCache.GetOrFetchRoundedCategoryIcon(categories[0].Id);
                if (version != _renderVersion) return;
                if (categoryIcon != null)
                {
                    SetIcon(_categoryIcon, ref _categorySprite, categoryIcon);
                    hasCategoryIcon = true;
                }
            }

            if (!hasCategoryIcon)
            {
                var categoryNames = string.Join("\n", categories.Select(x => x.Info.Name));

                _mapCategories.SetText(categoryNames);
                _mapCategories.SetActive(!string.IsNullOrEmpty(categoryNames));
                _categoryIcon.SetActive(false);
            }
            else
            {
                _mapCategories.SetActive(false);
                _categoryIcon.SetActive(true);
            }
        }

        _difficultyStar.SetText($"{(int)rankedMap.Rating.DiffStar}");
        _estimatedPassXp.SetActive(rankedMapWithScoresOfPlayer.EstimatedPassXp.HasValue);
        if (rankedMapWithScoresOfPlayer.EstimatedPassXp is { } xp)
            _estimatedPassXp.SetText(PassXpDisplay.FormatGain(xp));
        SetIcon(_guildIcon, ref _guildSprite, guildIcon);
        _guildIcon.SetActive(true);

        var isGivingPoint = rankedScores.Any(x => x is ValidRankedScore or AcceptedRankedScore);
        var isRefused = rankedScores.Any(x => x is RefusedRankedScore);
        var isPending = rankedScores.Any(x => x is PendingRankedScore);
        var isConfirmed = rankedScores.Any(x => x is AcceptedRankedScore);
        var isDenied = rankedScores.Any(x => x is InvalidRankedScore);

        var texture = (isGivingPoint, isRefused, isDenied, isPending, isConfirmed) switch
        {
            (isGivingPoint: true, false, false, false, false) => checkMarkTexture,
            (false, false, isDenied: true, false, false) => denyMarkTexture,
            (false, false, false, isPending: true, false) => questionMarkTexture,
            (isGivingPoint: true, false, false, false, isConfirmed: true) => checkShieldTexture,
            (false, isRefused: true, false, false, false) => denyShieldTexture,
            _ => rankedMap.Requirements.NeedConfirmation ? confirmationRequiredShieldTexture : null
        };

        _whiteMarkImage.SetActive(texture != null);
        if (texture != null) SetIcon(_whiteMarkImage, ref _markSprite, texture);
        SetActive(true);
    }

    private static void SetIcon(XUIImage image, ref Sprite? sprite, Texture2D texture)
    {
        if (sprite != null && sprite.texture == texture) return;
        Object.Destroy(sprite);
        sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            Vector2.zero, 100, 0, SpriteMeshType.FullRect);
        image.SetSprite(sprite);
    }

    public sealed override void BuildUI(Transform parent) => base.BuildUI(parent);
}