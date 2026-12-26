using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using GuildSaber.Api.Features.PointCurves.Http;

namespace GuildSaber.Api.Features.Guilds.Points.Http;

public static class PointRequests
{
    /// <param name="Info">Name and description of the new guild point.</param>
    /// <param name="CurveSettings">Difficulty rewards, accuracy bonus and map curve policy for this point.</param>
    /// <param name="ContextIds">Distinct contexts in this guild to score. Select at least one.</param>
    public sealed record CreatePoint(
        [property: Required, JsonRequired] PointResponses.PointInfo Info,
        [property: Required, JsonRequired] PointCurveRequests.UpdateSettings CurveSettings,
        [property: Required, JsonRequired, MinLength(1)] ContextId[] ContextIds
    );
}