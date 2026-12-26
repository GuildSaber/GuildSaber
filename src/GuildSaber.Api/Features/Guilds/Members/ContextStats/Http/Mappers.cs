using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;

namespace GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;

internal static class ContextStatMappers
{
    public static Expression<Func<ContextMember, MemberSummary>> MapMemberSummaryExpression
        => member => new MemberSummary(
            member.Xp,
            member.PointStats.Any(),
            member.CategoryXp
                .OrderBy(balance => balance.CategoryId)
                .Select(balance => new CategoryXpBalance(balance.CategoryId, balance.Xp))
                .ToArray());

    internal sealed record MemberSummary(Xp? Xp, bool HasPointStats, CategoryXpBalance[] Categories);

    public static MemberContextStat MapMemberContextStat(MemberSummary member, ContextStatRanks.RankedStat[] stats)
    {
        var referencePointId = stats.FirstOrDefault(x => x.CategoryId is null)?.PointId;

        return new MemberContextStat
        {
            ContextXp = member.Xp,
            CategoryXp = member.Categories,
            PassCountsWithRank = stats
                .Where(x => x.PointId == referencePointId)
                .Select(x => new PassCountWithRank(x.CategoryId, x.PassCount, x.PassRank))
                .ToArray(),
            SimplePointsWithRank = stats
                .Select(x => new SimplePointWithRank(x.PointId, x.CategoryId, x.Points, x.Name, x.PointRank))
                .ToArray()
        };
    }
}