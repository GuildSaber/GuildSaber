using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Mappers.BeatLeader;
using GuildSaber.Database.Models.Mappers.ScoreSaber;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.RankedMaps.Pipelines;

public class AddRankedMapPipeline(
    ServerDbContext dbContext,
    ScoreAddOrUpdatePipeline scoreAddOrUpdatePipeline,
    BeatLeaderApi beatLeaderApi,
    ScoreSaberApi scoreSaberApi,
    HmdResolverService hmdResolver,
    ControllerResolverService controllerResolver,
    ILogger<AddRankedMapPipeline> logger)
{
    private const int ScoreBatchSize = 128;

    public async Task ExecuteAsync(SongDifficulty songDifficulty, CancellationToken token)
    {
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Executing added pipeline for ranked map with SongDifficultyId {SongDifficultyId}",
                songDifficulty.Id);

        var cursor = 0;
        while (true)
        {
            var after = new ScoreId(cursor);
            var scores = await dbContext.Scores
                .Where(x => x.SongDifficultyId == songDifficulty.Id && x.Id > after)
                .OrderBy(x => x.Id)
                .Take(ScoreBatchSize)
                .ToArrayAsync(token);

            if (scores.Length == 0)
                break;

            foreach (var score in scores)
                await scoreAddOrUpdatePipeline.ExecuteAsync(score, token: token);

            cursor = scores[^1].Id.Value;
        }

        if (songDifficulty.BLLeaderboardId is not null)
        {
            var requestOption = new BeatLeaderApi.PaginatedRequestOptions<LeaderboardSortBy>
            {
                Page = 1,
                MaxPage = int.MaxValue,
                SortBy = LeaderboardSortBy.Rank,
                Order = Order.Asc,
                PageSize = 100
            };
            await foreach (var score in beatLeaderApi
                               .GetLeaderboardAsyncEnumerable(songDifficulty.BLLeaderboardId.Value, requestOption)
                               .SelectMany(x => x.TapError(error => logger.LogWarning(
                                       "BeatLeader score import stopped for song difficulty {SongDifficultyId}: {Error}",
                                       songDifficulty.Id, error))
                                   .GetValueOrDefault()?.Scores ?? [])
                               .WithCancellation(token))
            {
                var platformId = score.PlayerId.PlatformAccountId;

                if (await dbContext.FindByPlatformAsync(platformId, token) is not { } playerId)
                    continue;

                var abstractScore = await score.MapAsync(playerId, songDifficulty.Id,
                    await beatLeaderApi.FetchStatisticsForImportAsync(score.Id, logger, token),
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                await scoreAddOrUpdatePipeline.ImportAsync(abstractScore, platformId, token);
            }
        }

        if (songDifficulty.SSLeaderboardId is not null)
        {
            var requestOptions = new ScoreSaberApi.PaginatedRequestOptions<LeaderboardScoresSortBy>
            {
                Page = 1,
                MaxPage = int.MaxValue,
                SortBy = LeaderboardScoresSortBy.Score,
                PageSize = 100,
                SortDirection = SortDirection.Desc
            };

            await foreach (var score in scoreSaberApi
                               .GetLeaderboardScores(songDifficulty.SSLeaderboardId.Value, requestOptions, token)
                               .SelectMany(x => x.TapError(error => logger.LogWarning(
                                       "ScoreSaber score import stopped for song difficulty {SongDifficultyId}: {Error}",
                                       songDifficulty.Id, error))
                                   .GetValueOrDefault() ?? [])
                               .Where(x => x.PlayOutcome == PlayOutcome.Clear)
                               .WithCancellation(token))
            {
                var platformId = score.Player.Id.PlatformAccountId;

                if (await dbContext.FindByPlatformAsync(platformId, token) is not { } playerId)
                    continue;

                var abstractScore = await score.MapAsync(playerId, songDifficulty.Id,
                    await scoreSaberApi.FetchStatisticsForImportAsync(score.Id, logger, token),
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                await scoreAddOrUpdatePipeline.ImportAsync(abstractScore, platformId, token);
            }
        }

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed added pipeline for ranked map with SongDifficultyId {SongDifficultyId}",
                songDifficulty.Id);
    }
}