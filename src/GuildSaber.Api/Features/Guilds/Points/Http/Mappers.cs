using System.Linq.Expressions;
using GuildSaber.Api.Features.PointCurves.Http;
using ServerPoint = GuildSaber.Database.Models.Server.Guilds.Points.Point;
using static GuildSaber.Api.Features.Guilds.Points.Http.PointResponses;

namespace GuildSaber.Api.Features.Guilds.Points.Http;

public static class PointMappers
{
    private static Func<ServerPoint, ContextId[], Point>? _mapImpl;

    [Expandable(nameof(MapExpression))]
    public static Point Map(this ServerPoint point, ContextId[] contextIds)
        => (_mapImpl ??= MapExpression().Compile())(point, contextIds);

    public static Expression<Func<ServerPoint, ContextId[], Point>> MapExpression()
        => (point, contextIds) => new Point(
            point.Id, point.GuildId, new PointInfo(point.Info.Name, point.Info.Description),
            point.CurveSettings.Map(), contextIds);
}