using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds.ScoreVerdicts;

namespace GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;

public static class ScoreVerdictMappers
{
    public static Expression<Func<GuildScoreVerdict, ScoreVerdictResponses.ScoreVerdict>> MapScoreVerdictExpression
        => verdict => new ScoreVerdictResponses.ScoreVerdict(
            verdict.GuildId, verdict.ScoreId, verdict.Decision, verdict.DecidedAt);
}