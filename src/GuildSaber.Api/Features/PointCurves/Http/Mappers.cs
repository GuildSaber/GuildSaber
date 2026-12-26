using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedMaps;

namespace GuildSaber.Api.Features.PointCurves.Http;

internal static class PointCurveMappers
{
    private static Func<CurveSettings, PointCurveResponses.Settings>? _mapSettingsImpl;

    internal static PointCurveRequests.Sample[] Samples(CustomCurve curve)
        => Array.ConvertAll(curve.Points, x => new PointCurveRequests.Sample(x.X, x.Y));

    internal static PointCurveResponses.Curve Response(CurveSettings settings, RankedMapPointCurve? mapCurve)
        => new PointCurveResponses.Curve(
            Samples(mapCurve?.Curve ?? settings.Accuracy),
            mapCurve is not null,
            settings.MapCurvePolicy == PointCurvePolicy.EditableMapCurve,
            mapCurve?.UpdatedAt,
            mapCurve?.BenchmarkAccuracies ?? []);

    [Expandable(nameof(MapSettingsExpression))]
    internal static PointCurveResponses.Settings Map(this CurveSettings settings)
        => (_mapSettingsImpl ??= MapSettingsExpression().Compile())(settings);

    public static Expression<Func<CurveSettings, PointCurveResponses.Settings>> MapSettingsExpression()
        => settings => new PointCurveResponses.Settings(
            Samples(settings.Difficulty),
            Samples(settings.Accuracy),
            settings.AccuracyBonusRatio,
            MapPolicy(settings.MapCurvePolicy, settings.RunnerUpRewardFractions));

    private static PointCurveRequests.Policy MapPolicy(PointCurvePolicy policy, double[] runnerUpRewardFractions)
        => policy switch
        {
            PointCurvePolicy.Shared => new PointCurveRequests.Policy.Shared(),
            PointCurvePolicy.EditableMapCurve => new PointCurveRequests.Policy.EditableMapCurve(),
            PointCurvePolicy.ScoreDerivedMapCurve => new PointCurveRequests.Policy.ScoreDerivedMapCurve(
                runnerUpRewardFractions),
            _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, null)
        };
}