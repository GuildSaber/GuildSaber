using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;

namespace GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;

internal static class ContextStatMappers
{
    public static Expression<Func<ContextMember, MemberSummary>> MapMemberSummaryExpression
        => member => new MemberSummary(
            member.Xp,
            member.PointStats
                .Where(stat => stat.CategoryId == null)
                .OrderBy(stat => stat.PointId)
                .Select(stat => (PointId?)stat.PointId)
                .FirstOrDefault(),
            member.CategoryXp
                .OrderBy(balance => balance.CategoryId)
                .Select(balance => new CategoryXpBalance(balance.CategoryId, balance.Xp))
                .ToArray());

    internal sealed record MemberSummary(Xp? Xp, PointId? ReferencePointId, CategoryXpBalance[] Categories);

    public static Expression<Func<MemberPointStat, PassCountWithRank>> MapPassCountWithRankExpression(
        IQueryable<MemberPointStat> contextStats)
        => stat => new PassCountWithRank(
            stat.CategoryId,
            stat.PassCount,
            contextStats.Count(other => other.PointId == stat.PointId
                                        && other.CategoryId == stat.CategoryId
                                        && other.PassCount > stat.PassCount) + 1);

    public static Expression<Func<MemberPointStat, SimplePointWithRank>> MapSimplePointWithRankExpression(
        IQueryable<MemberPointStat> contextStats)
        => stat => new SimplePointWithRank(
            stat.PointId, stat.CategoryId, stat.Points, stat.Point.Info.Name,
            contextStats.Count(other => other.PointId == stat.PointId
                                        && other.CategoryId == stat.CategoryId
                                        && other.Points > stat.Points) + 1);
}