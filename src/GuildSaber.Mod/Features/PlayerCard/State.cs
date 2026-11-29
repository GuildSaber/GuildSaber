using System.Collections.Immutable;
using System.Linq;
using GuildSaber.Common.Extra;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using GuildSaber.Mod.Helpers;
using UnityEngine;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Mod.Features.PlayerCard;

public abstract record PlayerCardState
{
    public sealed record Loading : PlayerCardState;
    public sealed record Unavailable(string Reason) : PlayerCardState;
    public sealed record Ready(PlayerCardReady Data) : PlayerCardState;
    public sealed record Actions(PlayerCardActionData Data) : PlayerCardState;
}

public sealed record PlayerCardReady(
    string PlayerName,
    Texture2D? Avatar,
    Texture2D? GuildIcon,
    string? AchievementName,
    PlayerCardNextCheckpoint? Next,
    string Passes,
    ImmutableArray<string> Points,
    TrophiesData Trophies,
    PlayerCardProgress Progress,
    PlayerCardPalette Palette)
{
    public static PlayerCardReady Create(GuildSaberSnapshot snapshot,
                                         PlayerCardConfig config,
                                         Texture2D? avatar,
                                         Texture2D? guildIcon, bool canCustomize)
    {
        var progress = snapshot.AchievementProgress;
        var main = progress.MainLine;
        var automaticColor = main?.Current is CheckpointProgress.Visible current
            ? Color.FromArgb(current.Achievement.Info.Color)
            : Color.white;
        var colors = config.ColorSettings;
        PlayerCardPalette palette = (canCustomize, config.ColorMode) switch
        {
            (true, PlayerCardColorMode.Solid) => new PlayerCardPalette.Solid(colors.MainCardColor),
            (true, PlayerCardColorMode.Gradient) => new PlayerCardPalette.Gradient(
                colors.MainCardColor,
                colors.GradientColor0,
                colors.GradientColor1),
            _ => new PlayerCardPalette.Solid(automaticColor)
        };

        var globalPasses = snapshot.ContextStats.PassCountsWithRank.FirstOrDefault(x => x.CategoryId is null);
        var items = config.ShowOrderedAchievements ? progress.GetCardItems() : [];

        return new PlayerCardReady(
            PlayerName: snapshot.PlayerExtended.Player.PlayerInfo.Username,
            Avatar: avatar,
            GuildIcon: guildIcon,
            AchievementName: main is { Current: not null } or { Next: not null }
                ? main.GetCurrentCheckpointName() ?? main.Name
                : null,
            Next: PlayerCardNextCheckpoint.Create(main, snapshot.CurrentGuildExtended.Categories),
            Passes: globalPasses.Rank > 0
                ? $"{globalPasses.PassCount:N0} passes (#{globalPasses.Rank:N0})"
                : $"{globalPasses.PassCount:N0} passes",
            Points:
            [
                .. snapshot.ContextStats.SimplePointsWithRank
                    .Where(x => x.CategoryId is null)
                    .Select(x => $"{x.Points:0.##} {x.Name} (#{x.Rank})")
            ],
            Trophies: progress.Trophies,
            Progress: new PlayerCardProgress(
                [.. items.Select(PlayerCardProfileItem.Create)],
                items.GetCategorySummary(snapshot.CurrentGuildExtended.Categories
                    .Where(category => category.ContextId == snapshot.CurrentContextId)
                    .Select(category => category.Info.Name).ToArray())),
            Palette: palette);
    }
}

public sealed record PlayerCardActionData(
    ImmutableArray<PlayerCardGuild> Guilds,
    ImmutableArray<PlayerCardContext> Contexts,
    ContextId CurrentContextId)
{
    public string GuildContextName { get; init; } = string.Empty;

    public static PlayerCardActionData Create(
        GuildSaberSnapshot snapshot,
        ImmutableDictionary<GuildId, Texture2D> guildIcons)
        => new(
            [
                .. snapshot.AvailableGuilds.Select(guild => new PlayerCardGuild(
                    guild.Guild.Id,
                    guild.Guild.Info.Name,
                    guildIcons.GetValueOrDefault(guild.Guild.Id)))
            ],
            [
                .. snapshot.CurrentGuildExtended.Contexts
                    .Select(context => new PlayerCardContext(context.Id, context.Info.Name))
            ],
            snapshot.CurrentContextId)
        {
            GuildContextName = snapshot.GuildContextName
        };
}

public readonly record struct PlayerCardGuild(GuildId Id, string Name, Texture2D? Icon);
public readonly record struct PlayerCardContext(ContextId Id, string Name);

public abstract record PlayerCardPalette(Color Accent)
{
    public sealed record Solid(Color Color) : PlayerCardPalette(Color);
    public sealed record Gradient(Color Accent, Color Start, Color End) : PlayerCardPalette(Accent);
}

public readonly record struct PlayerCardSettingsState(
    bool Enabled,
    bool ShowOrderedAchievements,
    bool ShowHandle,
    bool CanCustomize,
    PlayerCardColorMode ColorMode,
    Color MainColor,
    Color GradientStart,
    Color GradientEnd)
{
    public static PlayerCardSettingsState Create(PlayerCardConfig config, bool canCustomize) => new(
        Enabled: config.Enabled,
        ShowOrderedAchievements: config.ShowOrderedAchievements,
        ShowHandle: config.ShowHandle,
        CanCustomize: canCustomize,
        ColorMode: config.ColorMode,
        MainColor: config.ColorSettings.MainCardColor,
        GradientStart: config.ColorSettings.GradientColor0,
        GradientEnd: config.ColorSettings.GradientColor1
    );
}

public enum PlayerCardPlacement
{
    Inactive,
    Menu,
    GameplayRunning,
    GameplayPaused
}