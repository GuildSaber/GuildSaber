using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;

public static class AchievementProfileRequests
{
    /// <param name="Items">Ordered profile items. An empty list hides all optional items.</param>
    public sealed record Selection([property: JsonRequired, Required] Item[] Items);

    /// <param name="Items">Ordered default profile items. An empty list clears the defaults.</param>
    /// <param name="MainLineId">Context line used for the headline checkpoint. Omit to clear the main line.</param>
    public sealed record Defaults(
        [property: JsonRequired, Required] Item[] Items,
        AchievementLineId? MainLineId = null);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Achievement), "Achievement")]
    [JsonDerivedType(typeof(Line), "Line")]
    public closed record Item
    {
        public sealed record Achievement([property: JsonRequired] AchievementId AchievementId) : Item;
        public sealed record Line([property: JsonRequired] AchievementLineId LineId) : Item;
    }
}