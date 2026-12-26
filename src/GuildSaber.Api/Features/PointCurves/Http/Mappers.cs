using GuildSaber.Database.Models.Server.Guilds.Points;

namespace GuildSaber.Api.Features.PointCurves.Http;

internal static class PointCurveMappers
{
    internal static PointCurveRequests.Sample[] Samples(CustomCurve curve)
        => Array.ConvertAll(curve.Points, x => new PointCurveRequests.Sample(x.X, x.Y));

    internal static PointCurveResponses.Curve Response(PointCurveService.Scope scope) => new(
        Samples(scope.Override?.Curve ?? scope.Point.CurveSettings.Accuracy),
        scope.Override is not null,
        scope.Point.CurveSettings.MapCurvePolicy == PointCurvePolicy.EditableMapCurve,
        scope.Override?.UpdatedAt,
        scope.Override?.BenchmarkAccuracies ?? []);

    internal static PointCurveResponses.Settings Map(this CurveSettings settings) => new(
        Samples(settings.Difficulty),
        Samples(settings.Accuracy),
        settings.AccuracyBonusRatio,
        settings.MapCurvePolicy switch
        {
            PointCurvePolicy.Shared => new PointCurveRequests.Policy.Shared(),
            PointCurvePolicy.EditableMapCurve => new PointCurveRequests.Policy.EditableMapCurve(),
            _ => new PointCurveRequests.Policy.ScoreDerivedMapCurve(settings.RunnerUpRewardFractions)
        });
}