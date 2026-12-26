namespace GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;

public static class ContextStatResponses
{
    public readonly record struct MemberContextStat(
        SimplePointWithRank[] SimplePointsWithRank,
        PassCountWithRank[] PassCountsWithRank,
        Xp? ContextXp = null,
        CategoryXpBalance[]? CategoryXp = null
    );

    public readonly record struct CategoryXpBalance(CategoryId CategoryId, Xp Xp);

    public readonly record struct PassCountWithRank(
        CategoryId? CategoryId,
        int PassCount,
        int Rank
    );

    public readonly record struct SimplePointWithRank(
        PointId PointId,
        CategoryId? CategoryId,
        float Points,
        string Name,
        int Rank
    );
}