using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Database.Models.Server.Scores;

namespace GuildSaber.Database.Models.Mappers.ScoreSaber;

public static class ScoreStatisticsMappers
{
    public static ScoreStatistics? Map(this ScoreStats? self) => self is null
        ? null
        : new ScoreStatistics
        {
            WinTracker = self.MapWinTracker(),
            HitTracker = self.MapHitTracker(),
            AccuracyTracker = self.MapAccuracyTracker(),
            ScoreGraphTracker = new ScoreGraphTracker(self.ScoreGraph
                .Select(static value => (float)value)
                .ToList())
        };

    private static WinTracker MapWinTracker(this ScoreStats self) => new(
        IsWin: self.Passed,
        EndTime: (float)self.EndTime,
        JumpDistance: (float?)self.JumpDistance,
        AverageHeight: (float)self.AverageHeight,
        TotalScore: self.TotalScore,
        MaxScore: self.MaxScore)
    {
        PauseStatistics = self.PauseCount is { } count and >= 0
                          && self.PauseTotalDurationSeconds is { } seconds and >= 0 and <= float.MaxValue
            ? new PauseStatistics(count, (float)seconds)
            : null,
        AverageHeadPosition = self.AverageHeadPosition.Map()
    };

    private static AverageHeadPosition Map(this HeadPosition self) => new((float)self.X, (float)self.Y, (float)self.Z);

    private static HitTracker MapHitTracker(this ScoreStats self) => new(
        Max115Streak: self.Max115Streak,
        LeftTiming: (float)self.LeftTiming,
        RightTiming: (float)self.RightTiming,
        LeftMiss: self.LeftMiss,
        RightMiss: self.RightMiss,
        LeftBadCuts: self.LeftBadCuts,
        RightBadCuts: self.RightBadCuts,
        LeftBombs: self.LeftBombs,
        RightBombs: self.RightBombs
    );

    private static AccuracyTracker MapAccuracyTracker(this ScoreStats self) => new(
        AccRight: (float)self.AccRight,
        AccLeft: (float)self.AccLeft,
        LeftPreSwing: (float)self.LeftPreswing,
        RightPreSwing: (float)self.RightPreswing,
        LeftPostSwing: (float)self.LeftPostswing,
        RightPostSwing: (float)self.RightPostswing,
        LeftTimeDependence: (float)self.LeftTimeDependence,
        RightTimeDependence: (float)self.RightTimeDependence,
        LeftAverageCutGraphGrid: Array.ConvertAll(self.LeftAverageCut, static value => (float)value),
        RightAverageCutGraphGrid: Array.ConvertAll(self.RightAverageCut, static value => (float)value),
        AccuracyGrid: self.GridCutDetails.Grid.MapAccuracyGrid()
    );

    private static float[] MapAccuracyGrid(this GridCell[] grid)
    {
        var scores = Array.ConvertAll(grid, static cell => (float)cell.AvgScore);

        if (scores.Length != 12) return scores;

        // ScoreSaber lists the top row first, while GuildSaber stores the bottom row first.
        for (var column = 0; column < 4; column++)
            (scores[column], scores[column + 8]) = (scores[column + 8], scores[column]);

        return scores;
    }
}