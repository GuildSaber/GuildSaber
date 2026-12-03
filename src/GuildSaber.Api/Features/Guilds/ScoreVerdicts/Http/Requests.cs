using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;

public static class ScoreVerdictRequests
{
    public enum ReviewStatus { Pending, Reviewed }

    /// <param name="Decision">The scoring team's decision for this score throughout the guild.</param>
    public sealed record SetScoreVerdict(
        [property: JsonRequired, EnumDataType(typeof(ScoreVerdictDecision))] ScoreVerdictDecision Decision);
}