using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;

public static class AchievementLineRequests
{
    /// <param name="IncludeCheckpoints">
    /// Include ordered public checkpoint IDs. Defaults to false, which omits checkpoint IDs.
    /// </param>
    public readonly record struct CatalogFilters(
        [property: FromQuery(Name = "includeCheckpoints")] bool IncludeCheckpoints = false);

    /// <param name="Name">Display name, between 1 and 64 characters.</param>
    /// <param name="AchievementIds">Distinct context achievement IDs in checkpoint order. An empty array clears the line.</param>
    public sealed record Definition(
        [property: Required, StringLength(64, MinimumLength = 1)] string Name,
        [property: JsonRequired, Required] AchievementId[] AchievementIds);
}