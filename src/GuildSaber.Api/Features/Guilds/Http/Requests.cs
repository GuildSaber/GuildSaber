using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Http;

public static class GuildRequests
{
    /// <param name="Expected">The requirements shown when editing started. A stale selection returns 409.</param>
    /// <param name="Requirements">New rules for future joins and applications. Omit an optional limit to clear it.</param>
    public sealed record SetGuildAdmission(
        [property: Required, JsonRequired] GuildResponses.GuildRequirements Expected,
        [property: Required, JsonRequired] GuildResponses.GuildRequirements Requirements
    );

    public enum EGuildSorter
    {
        Id = 0,
        Popularity = 1,
        Name = 2,
        CreationDate = 3,
        MapCount = 4,
        MemberCount = 5
    }

    public record CreateGuild(
        GuildResponses.GuildInfo Info,
        GuildResponses.GuildRequirements Requirements
    );
}