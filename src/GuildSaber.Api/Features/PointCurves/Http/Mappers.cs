using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedMaps;

namespace GuildSaber.Api.Features.PointCurves.Http;

internal static class PointCurveMappers
{
    internal static PointCurveRequests.Sample[] Samples(CustomCurve curve)
        => Array.ConvertAll(curve.Points, x => new PointCurveRequests.Sample(x.X, x.Y));

    internal static PointCurveResponses.Curve Response(CurveSettings settings, RankedMapPointCurve? mapCurve)
        => new PointCurveResponses.Curve(
            Samples(mapCurve?.Curve ?? settings.Accuracy),
            mapCurve is not null,
            settings.MapCurvePolicy == PointCurvePolicy.EditableMapCurve,
            mapCurve?.UpdatedAt,
            mapCurve?.BenchmarkAccuracies ?? []);

    internal static PointCurveResponses.Settings Settings(CurveSettings settings)
        => new PointCurveResponses.Settings(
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