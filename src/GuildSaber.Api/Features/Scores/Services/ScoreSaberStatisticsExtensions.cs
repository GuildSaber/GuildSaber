using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;

namespace GuildSaber.Api.Features.Scores.Services;

internal static class ScoreSaberStatisticsExtensions
{
    // ScoreSaber can serve pause statistics even when HasReplay is false.
    public static async Task<ScoreStats?> FetchStatisticsForImportAsync(
        this ScoreSaberApi api, ScoreSaberScoreId scoreId, ILogger logger, CancellationToken token)
        => (await api.GetScoreStatisticsAsync(scoreId, token))
            .TapError(error => logger.LogWarning("Importing ScoreSaber score {ScoreId} without stats: {Error}",
                scoreId, error))
            .GetValueOrDefault();
}