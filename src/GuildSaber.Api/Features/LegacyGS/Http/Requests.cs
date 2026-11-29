using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;

namespace GuildSaber.Api.Features.LegacyGS.Http;

public static class LegacyGuildSaberRequests
{
    /// <param name="CategoryBindings">Verified category associations for an upgrade that predates recorded legacy IDs.</param>
    public sealed record MapImport([property: Required, JsonRequired] CategoryBinding[] CategoryBindings);

    /// <param name="LegacyCategoryId">Category ID in old GuildSaber.</param>
    /// <param name="CategoryId">Existing category ID in the guild's default context.</param>
    public readonly record struct CategoryBinding(
        [property: JsonRequired] LegacyCategoryId LegacyCategoryId,
        [property: JsonRequired] CategoryId CategoryId);
}