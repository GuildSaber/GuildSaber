using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Scores.Services;

internal static class ScoreSaberStatisticsExtensions
{
    public static async Task<HashSet<(PlayerId, SongDifficultyId, ScoreSaberScoreId)>> WithPauseStatisticsAsync(
        this IQueryable<ScoreSaberScore> scores, IEnumerable<ScoreSaberScoreId> scoreIds, CancellationToken token)
    {
        var ids = scoreIds.ToArray();
        var stored = await scores
            .Where(x => ((IEnumerable<ScoreSaberScoreId>)ids).Contains(x.ScoreSaberScoreId)
                        && x.Statistics != null && x.Statistics.WinTracker.PauseStatistics != null)
            .Select(x => new { x.PlayerId, x.SongDifficultyId, x.ScoreSaberScoreId })
            .ToArrayAsync(token);

        return stored
            .Select(x => (x.PlayerId, x.SongDifficultyId, x.ScoreSaberScoreId))
            .ToHashSet();
    }

    // ScoreSaber can serve pause statistics even when HasReplay is false.
    public static async Task<ScoreStats?> FetchStatisticsForImportAsync(
        this ScoreSaberApi api, ScoreSaberScoreId scoreId, ILogger logger, CancellationToken token)
        => (await api.GetScoreStatisticsAsync(scoreId, token))
            .TapError(error => logger.LogWarning("Importing ScoreSaber score {ScoreId} without stats: {Error}",
                scoreId, error))
            .GetValueOrDefault();
}