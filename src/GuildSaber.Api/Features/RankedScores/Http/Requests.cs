namespace GuildSaber.Api.Features.RankedScores.Http;

public static class RankedScoreRequests
{
    /// <summary>
    /// Filters for querying ranked scores.
    /// </summary>
    /// <param name="RankedScoreTypes">
    /// If not None, only returns selected ranked scores with any of the specified ranked score types.
    /// </param>
    /// <param name="DifficultyStarFrom">The minimum difficulty star rating to filter scores.</param>
    /// <param name="DifficultyStarTo">The maximum difficulty star rating to filter scores.</param>
    /// <param name="AccuracyStarFrom">The minimum accuracy star rating to filter scores.</param>
    /// <param name="AccuracyStarTo">The maximum accuracy star rating to filter scores.</param>
    /// <param name="BpmFrom">The minimum BPM to filter scores.</param>
    /// <param name="BpmTo">The maximum BPM to filter scores.</param>
    /// <param name="CategoryIds">
    /// Restrict scores to ranked maps in the specified categories. Omit or leave empty to include all maps.
    /// </param>
    /// <param name="MatchAnyCategory">
    /// By default, a map must match at least one selected category. Set to false to require every selected category.
    /// </param>
    public record struct Filters(
        [property: FromQuery(Name = "rankedScoreTypes")] ERankedScoreType RankedScoreTypes = ERankedScoreType.None,
        [property: FromQuery(Name = "difficultyStarFrom")] float? DifficultyStarFrom = null,
        [property: FromQuery(Name = "difficultyStarTo")] float? DifficultyStarTo = null,
        [property: FromQuery(Name = "accuracyStarFrom")] float? AccuracyStarFrom = null,
        [property: FromQuery(Name = "accuracyStarTo")] float? AccuracyStarTo = null,
        [property: FromQuery(Name = "bpmFrom")] float? BpmFrom = null,
        [property: FromQuery(Name = "bpmTo")] float? BpmTo = null,
        [property: FromQuery(Name = "categoryIds")] int[]? CategoryIds = null,
        [property: FromQuery(Name = "matchAnyCategory")] bool MatchAnyCategory = true
    );

    [Flags]
    public enum ERankedScoreType
    {
        None = 0,
        Valid = 1 << 0,
        Invalid = 1 << 1,
        Pending = 1 << 2,
        Accepted = 1 << 3,
        Refused = 1 << 4,
        PointGiving = Valid | Accepted,
        NonPointGiving = Invalid | Pending | Refused,
        NonPointGivingNoPending = Invalid | Refused,
        All = Valid | Invalid | Pending | Accepted | Refused
    }

    public enum ERankedScoreSorter
    {
        Points = 0,
        DifficultyStar = 1,
        AccuracyStar = 2,
        Score = 3,
        Accuracy = 4,
        ScoreTime = 5,
        EditTime = 6
    }
}