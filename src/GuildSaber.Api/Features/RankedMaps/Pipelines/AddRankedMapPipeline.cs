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
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;

namespace GuildSaber.Api.Features.RankedMaps.Pipelines;

/// <summary>Imports leaderboard plays for a newly ranked difficulty across the players' contexts.</summary>
public class AddRankedMapPipeline(
    ServerDbContext dbContext,
    PlatformPlayerLookup players,
    ScoreAddOrUpdatePipeline scoreAddOrUpdatePipeline,
    BeatLeaderApi beatLeaderApi,
    ScoreSaberApi scoreSaberApi,
    HmdResolverService hmdResolver,
    ControllerResolverService controllerResolver,
    ILogger<AddRankedMapPipeline> logger)
{
    public Task ExecuteAsync(SongDifficulty songDifficulty, CancellationToken token)
        => ExecuteAsync(songDifficulty, null, token);

    internal async Task ExecuteAsync(
        SongDifficulty songDifficulty, Action<ContextId, PlayerId>? recordMember, CancellationToken token)
    {
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Executing added pipeline for ranked map with SongDifficultyId {SongDifficultyId}",
                songDifficulty.Id);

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

                if (await players.FindByPlatformAsync(dbContext, platformId, token) is not { } playerId)
                    continue;

                // A malformed timestamp must not block scoring stored plays or the synced context.
                if (!long.TryParse(score.TimeSet, out var seconds)
                    || seconds < DateTimeOffset.MinValue.ToUnixTimeSeconds()
                    || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
                {
                    logger.LogWarning("Skipping BeatLeader score {ScoreId} with an invalid timestamp", score.Id);
                    continue;
                }

                var abstractScore = await score.MapAsync(playerId, songDifficulty.Id,
                    await beatLeaderApi.FetchStatisticsForImportAsync(score.Id, logger, token),
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                await ImportAsync(abstractScore, platformId);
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

            await foreach (var page in scoreSaberApi.GetLeaderboardScores(
                               songDifficulty.SSLeaderboardId.Value, requestOptions, token))
            {
                if (!page.TryGetValue(out var scores, out var error))
                {
                    logger.LogWarning("ScoreSaber score import stopped for song difficulty {SongDifficultyId}: {Error}",
                        songDifficulty.Id, error);
                    break;
                }

                if (scores is not { Length: > 0 }) break;

                var known = await dbContext.ScoreSaberScores
                    .Where(x => x.SongDifficultyId == songDifficulty.Id)
                    .WithPauseStatisticsAsync(scores.Select(x => x.Id), token);

                foreach (var score in scores)
                {
                    if (score.PlayOutcome != PlayOutcome.Clear) continue;

                    var platformId = score.Player.Id.PlatformAccountId;

                    if (await players.FindByPlatformAsync(dbContext, platformId, token) is not { } playerId)
                        continue;

                    var statistics = known.Contains((playerId, songDifficulty.Id, score.Id))
                        ? null
                        : await scoreSaberApi.FetchStatisticsForImportAsync(score.Id, logger, token);
                    var play = await score.MapAsync(playerId, songDifficulty.Id, statistics,
                        hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                    await ImportAsync(play, platformId);
                }
            }
        }

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed added pipeline for ranked map with SongDifficultyId {SongDifficultyId}",
                songDifficulty.Id);

        async Task ImportAsync(AbstractScore score, PlatformAccountId platformId)
        {
            if (recordMember is null)
            {
                await scoreAddOrUpdatePipeline.ImportLiveAsync(score, platformId, token);
                return;
            }

            if (await scoreAddOrUpdatePipeline.ImportAsync(score, platformId, token) is not { } result) return;

            foreach (var context in result.RankedContexts)
                recordMember(context.Id, score.PlayerId);
        }
    }
}