using GuildSaber.Api.Features.RankedScores.Http;

namespace GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;

public static class ScoreVerdictResponses
{
    public sealed record ScoreVerdict(
        GuildId GuildId,
        ScoreId ScoreId,
        ScoreVerdictDecision Decision,
        DateTimeOffset DecidedAt);

    public sealed record ScoreReview(RankedScoreResponses.RankedScoreWithRankedMap Entry, ScoreVerdict? Verdict);
}