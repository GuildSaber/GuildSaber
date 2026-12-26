using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Http;

public static class GuildRequests
{
    private const int MaxContextNameLength = 64;
    private const int MaxContextDescriptionLength = 128;

    /// <param name="Expected">The requirements shown when editing started. A stale selection returns 409.</param>
    /// <param name="Requirements">New rules for future joins and applications. Omit an optional limit to clear it.</param>
    public sealed record SetGuildAdmission(
        [property: Required, JsonRequired] GuildResponses.GuildRequirements Expected,
        [property: Required, JsonRequired] GuildResponses.GuildRequirements Requirements
    );

    /// <param name="Name">Display name of the new context, up to 64 characters.</param>
    /// <param name="Description">Optional description of up to 128 characters. Defaults to empty.</param>
    public sealed record CreateContext(
        [property: Required, JsonRequired, StringLength(MaxContextNameLength, MinimumLength = 1),
                   RegularExpression(@"[^\x00]*")] string Name,
        [property: MaxLength(MaxContextDescriptionLength), RegularExpression(@"[^\x00]*")] string? Description = null
    );

    /// <param name="Name">Replacement display name, up to 64 characters.</param>
    /// <param name="Description">Replacement description, up to 128 characters. Omit or send null to clear it.</param>
    public sealed record UpdateContext(
        [property: Required, JsonRequired, StringLength(MaxContextNameLength, MinimumLength = 1),
                   RegularExpression(@"[^\x00]*")] string Name,
        [property: MaxLength(MaxContextDescriptionLength), RegularExpression(@"[^\x00]*")] string? Description = null
    );

    /// <param name="ConfirmName">The exact, case-sensitive context name entered to confirm permanent deletion.</param>
    public record struct DeleteContextOptions(
        [property: FromQuery(Name = "confirmName"), Required, StringLength(MaxContextNameLength, MinimumLength = 1)]
        string ConfirmName
    );

    /// <param name="SourceContextId">The guild context whose categories and rankings remain editable.</param>
    /// <param name="TargetContextId">A different context in the guild that receives those categories and rankings.</param>
    public sealed record SetContextSync(
        [property: JsonRequired] ContextId SourceContextId,
        [property: JsonRequired] ContextId TargetContextId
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