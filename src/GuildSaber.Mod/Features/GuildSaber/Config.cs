using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GuildSaber.Mod.Features.MenuTweaks.RankedMapStats;
using GuildSaber.Mod.Features.PlayerCard;
using IPA.Config.Stores;
using IPA.Config.Stores.Attributes;
using IPA.Config.Stores.Converters;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace GuildSaber.Mod.Features.GuildSaber;

public class GuildSaberConfig
{
    public bool Enabled { get; init; } = true;
    public virtual ApiEnv ApiEnv { get; set; } = ApiEnv.Dev;

    public virtual string? CustomApiUrl
    {
        get;
        set
        {
            CustomServer = GuildSaberServer.ParseCustom(value);
            field = CustomServer?.CustomApiUrl ?? value;
        }
    }

    public GuildId GuildId { get; set; } = new(-1);
    public ContextId ContextId { get; set; } = new(-1);

    [UseConverter(typeof(ListConverter<SavedGuildContext>))]
    public virtual List<SavedGuildContext> GuildContexts { get; set; } = [];

    public PlayerCardConfig PlayerCard { get; init; } = new();
    public RankedMapStatsConfig RankedMapStats { get; init; } = new();

    internal GuildSaberServer? CustomServer { get; private set; }
    internal GuildSaberServer? Server => ApiEnv == ApiEnv.Custom ? CustomServer : GuildSaberServer.Preset(ApiEnv);

    internal GuildId? GetSavedGuild()
    {
        if (Server is not { } server) return null;

        // Configs from before per-server selection kept the active guild in GuildId.
        var useSavedGuild = GuildContexts.Count == 0 && ApiEnv != ApiEnv.Custom;
        GuildId? lastGuild = null;
        foreach (var choice in GuildContexts)
        {
            if (!server.Matches(choice.Environment, choice.CustomApiUrl)) continue;
            if (choice.IsCurrentGuild) return choice.GuildId;

            useSavedGuild |= choice.GuildId == GuildId;
            lastGuild = choice.GuildId;
        }

        return useSavedGuild ? GuildId : lastGuild;
    }

    internal ContextId? GetSavedContext(GuildId guildId)
        => ApiEnv != ApiEnv.Custom && GuildContexts.Count == 0 && GuildId == guildId
            ? ContextId
            : GuildContexts.Where(x => x.GuildId == guildId && Server?.Matches(x.Environment, x.CustomApiUrl) == true)
                .Select(x => (ContextId?)x.ContextId).LastOrDefault();

    internal void RememberContext(GuildId guildId, ContextId contextId)
    {
        if (Server is not { } server) return;

        GuildId = guildId;
        ContextId = contextId;
        var choice = new SavedGuildContext(ApiEnv, guildId, contextId)
            { CustomApiUrl = server.CustomApiUrl, IsCurrentGuild = true };
        if (!GuildContexts.Contains(choice))
            GuildContexts =
            [
                .. GuildContexts.Where(x => x.GuildId != guildId || !server.Matches(x.Environment, x.CustomApiUrl))
                    .Select(x => x.IsCurrentGuild && server.Matches(x.Environment, x.CustomApiUrl)
                        ? x with { IsCurrentGuild = false }
                        : x),
                choice
            ];
    }
}

public record struct SavedGuildContext(ApiEnv Environment, GuildId GuildId, ContextId ContextId)
{
    public string? CustomApiUrl { get; set; }
    public bool IsCurrentGuild { get; set; }
}

/// <summary>
/// API Environment
/// </summary>
/// <remarks>Order must be maintained as it's used for dropdown index</remarks>
public enum ApiEnv
{
    Prod,
    Dev,
    Local,
    Custom
}