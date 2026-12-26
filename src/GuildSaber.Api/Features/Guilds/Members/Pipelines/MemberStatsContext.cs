using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Points;

namespace GuildSaber.Api.Features.Guilds.Members.Pipelines;

/// <summary>Only point weights are needed to turn scored plays into member totals.</summary>
internal sealed record MemberStatsContext(GuildId GuildId, ContextId Id, IReadOnlyList<PointWeight> Points)
{
    internal static readonly Func<Context, MemberStatsContext> From = Project().Compile();

    internal static Expression<Func<Context, MemberStatsContext>> Project(Point.PointId? pointId = null)
        => context => new MemberStatsContext(
            context.GuildId,
            context.Id,
            context.Points
                .Where(point => pointId == null || point.Id == pointId)
                .Select(point => new PointWeight(point.Id, point.WeightingSettings))
                .ToArray());
}

internal readonly record struct PointWeight(Point.PointId Id, WeightingSettings WeightingSettings);