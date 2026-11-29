using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.RankedScores;

namespace GuildSaber.Api.Features.RankedScores;

public static class RankedScoreExtensions
{
    public static Expression<Func<RankedScore, bool>> IsValidPassesExpression =>
        x => x is PointGivingRankedScore && x.RankedMap.Context.Points.Any(point => point.Id == x.PointId);

    public static Expression<Func<RankedScore, bool>> IsValidOrPendingExpression =>
        x => (x is PointGivingRankedScore || x.IsSelected && x is PendingRankedScore)
             && x.RankedMap.Context.Points.Any(point => point.Id == x.PointId);
}