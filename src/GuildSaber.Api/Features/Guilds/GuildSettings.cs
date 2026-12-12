using System.ComponentModel.DataAnnotations;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Database.Models.Server.Players;

namespace GuildSaber.Api.Features.Guilds;

public class GuildSettings
{
    public const string GuildSettingsSectionKey = "GuildSettings";

    [Required] public required GuildCreationSettings Creation { get; init; }
    public GuildContextSettings Contexts { get; init; } = new();
}

public class GuildCreationSettings
{
    [Required] public PlayerSubscriptionInfo.ESubscriptionTier RequiredSubscriptionTier { get; init; }
    [Required, Range(0, 5)] public int MaxGuildCountPerUser { get; init; }
}