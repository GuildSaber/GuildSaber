using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models.Responses;

namespace GuildSaber.Api.Features.Scores.Services;

internal static class BeatLeaderStatisticsExtensions
{
    public static async Task<Result<ScoreStatistics?>> FetchStatisticsForImportAsync(
        this BeatLeaderApi api, BeatLeaderScoreId scoreId, ILogger logger, CancellationToken token)
    {
        var statistics = await api.GetScoreStatisticsAsync(scoreId, token);
        return statistics.IsSuccess
            ? statistics
            : await api.GetScoreStatisticsAsync(scoreId, token).TapError(error =>
                logger.LogWarning("Deferring BeatLeader statistics for score {BeatLeaderScoreId}: {Error}",
                    scoreId, error));
    }
}