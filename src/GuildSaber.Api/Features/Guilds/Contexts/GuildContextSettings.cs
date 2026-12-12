using System.ComponentModel.DataAnnotations;

namespace GuildSaber.Api.Features.Guilds.Contexts;

public sealed class GuildContextSettings
{
    [Range(1, int.MaxValue)] public int RequiredBoostPoints { get; init; } = 100;
}