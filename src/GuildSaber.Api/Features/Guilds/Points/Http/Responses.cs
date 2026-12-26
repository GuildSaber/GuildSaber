using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using GuildSaber.Api.Features.PointCurves.Http;

namespace GuildSaber.Api.Features.Guilds.Points.Http;

public static class PointResponses
{
    /// <param name="Name">Display name, 2 to 6 characters after trimming. Unique within the guild ignoring case.</param>
    /// <param name="Description">Description, 1 to 256 characters after trimming.</param>
    public sealed record PointInfo(
        [property: Required, JsonRequired, RegularExpression(@"[^\x00]*")] string Name,
        [property: Required, JsonRequired, RegularExpression(@"[^\x00]*")] string Description
    );

    public sealed record Point(
        PointId Id,
        GuildId GuildId,
        PointInfo Info,
        PointCurveResponses.Settings CurveSettings,
        ContextId[] ContextIds
    );
}