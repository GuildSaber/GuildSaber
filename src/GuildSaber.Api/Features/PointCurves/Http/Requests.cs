using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.PointCurves.Http;

public static class PointCurveRequests
{
    /// <param name="X">Difficulty stars or an accuracy fraction from zero to one, depending on the curve.</param>
    /// <param name="Y">Base points for difficulty or the fraction of the accuracy bonus awarded.</param>
    public readonly record struct Sample([property: JsonRequired] double X, [property: JsonRequired] double Y);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Shared), "Shared")]
    [JsonDerivedType(typeof(EditableMapCurve), "EditableMapCurve")]
    [JsonDerivedType(typeof(ScoreDerivedMapCurve), "ScoreDerivedMapCurve")]
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public closed record Policy
    {
        public sealed record Shared : Policy;
        public sealed record EditableMapCurve : Policy;

        /// <param name="RunnerUpRewardFractions">
        /// Up to ten fractions from zero to one in non-increasing order, starting with the second-best benchmark.
        /// </param>
        public sealed record ScoreDerivedMapCurve([property: JsonRequired] double[] RunnerUpRewardFractions) : Policy;
    }

    /// <param name="DifficultyCurve">Base points by difficulty, with samples strictly ordered by stars.</param>
    /// <param name="DefaultAccuracyCurve">
    /// Shared accuracy bonus fractions, ordered by accuracy from zero to one or in reverse.
    /// An empty array is allowed when the bonus ratio is zero.
    /// </param>
    /// <param name="AccuracyBonusRatio">Maximum accuracy bonus as a nonnegative fraction of base points.</param>
    /// <param name="Policy">Use the shared curve, allow editable map overrides or derive overrides from scores.</param>
    public sealed record UpdateSettings(
        [property: JsonRequired] Sample[] DifficultyCurve,
        [property: JsonRequired] Sample[] DefaultAccuracyCurve,
        [property: JsonRequired] double AccuracyBonusRatio,
        [property: JsonRequired] Policy Policy);

    /// <param name="Points">Bonus fractions ordered by accuracy, including both zero and one.</param>
    public sealed record PutCurve([property: JsonRequired] Sample[] Points);

    /// <param name="Points">Proposed accuracy curve. Omit or send null to use the map's effective curve.</param>
    /// <param name="Accuracies">Accuracy fractions to evaluate. Omit or send null to evaluate 0, 0.5, 0.9 and 1.</param>
    public sealed record Preview(Sample[]? Points = null, double[]? Accuracies = null);
}