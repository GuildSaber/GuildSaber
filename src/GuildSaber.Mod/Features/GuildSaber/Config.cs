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
    public ApiEnv ApiEnv { get; set; } = ApiEnv.Dev;

    public GuildId GuildId { get; set; } = new(-1);
    public ContextId ContextId { get; set; } = new(-1);

    [UseConverter(typeof(ListConverter<SavedGuildContext>))]
    public List<SavedGuildContext> GuildContexts { get; set; } = [];

    public PlayerCardConfig PlayerCard { get; init; } = new();
    public RankedMapStatsConfig RankedMapStats { get; init; } = new();

    internal ContextId? GetSavedContext(GuildId guildId)
        => GuildContexts.Count == 0 && GuildId == guildId
            ? ContextId
            : GuildContexts.Where(x => x.Environment == ApiEnv && x.GuildId == guildId)
                .Select(x => (ContextId?)x.ContextId).FirstOrDefault();

    internal void RememberContext(GuildId guildId, ContextId contextId)
    {
        GuildId = guildId;
        ContextId = contextId;
        var choice = new SavedGuildContext(ApiEnv, guildId, contextId);
        if (!GuildContexts.Contains(choice))
            GuildContexts = [.. GuildContexts.Where(x => x.Environment != ApiEnv || x.GuildId != guildId), choice];
    }
}

public record struct SavedGuildContext(ApiEnv Environment, GuildId GuildId, ContextId ContextId);

/// <summary>
/// API Environment
/// </summary>
/// <remarks>Order must be maintained as it's used for dropdown index</remarks>
public enum ApiEnv
{
    Prod,
    Dev,
    Local
}