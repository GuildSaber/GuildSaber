using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Errors;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Mappers.ScoreSaber;

namespace GuildSaber.Api.Features.Scores.Workers;

public sealed class ScoreSaberScoreSyncWorker(
    ScoreSaberApi scoreSaberApi,
    ScoreSaberSocketStream scoreSaberSocketStream,
    IServiceScopeFactory serviceScopeFactory,
    ILogger<ScoreSaberScoreSyncWorker> logger)
    : BackgroundService
{
    private readonly TimeSpan _reconnectAfter = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var (dbContext, players, hmdResolver, controllerResolver, scoreAddOrUpdatePipeline, memberPointStatsPipeline,
            memberAchievementStatsPipeline) = (
            scope.ServiceProvider.GetRequiredService<ServerDbContext>(),
            scope.ServiceProvider.GetRequiredService<PlatformPlayerLookup>(),
            scope.ServiceProvider.GetRequiredService<HmdResolverService>(),
            scope.ServiceProvider.GetRequiredService<ControllerResolverService>(),
            scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>(),
            scope.ServiceProvider.GetRequiredService<MemberPointStatsPipeline>(),
            scope.ServiceProvider.GetRequiredService<MemberAchievementStatsPipeline>()
        );

        do
        {
            await foreach (var result in scoreSaberSocketStream.WithCancellation(token))
            {
                if (!result.TryGetValue(out var response, out var error))
                {
                    if (error is ClientWebSocketStreamError.DeserializationError invalid)
                    {
                        logger.LogWarning(invalid.Exception, "Skipping an invalid ScoreSaber message");
                        continue;
                    }

                    logger.LogError("ScoreSaber WebSocket error: {Error}", error);
                    break;
                }

                var (score, leaderboard) = response;
                var platformId = score.LeaderboardPlayerInfo.Id.PlatformAccountId;

                if (await players.FindByPlatformAsync(dbContext, platformId, token) is not { } playerId)
                    continue;

                if (!(await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
                        leaderboard.Id, leaderboard.SongHash, leaderboard.Difficulty.EDifficulty,
                        leaderboard.Difficulty.GameMode, dbContext, token))
                    .TryGetValue(out var difficultyId)) continue;

                // The socket omits the play outcome and statistics.
                if (!(await scoreSaberApi.GetScoreAsync(score.Id, token)).TryGetValue(out var details, out var failure))
                {
                    logger.LogWarning("Skipping ScoreSaber score {ScoreId}: {Error}", score.Id, failure);
                    continue;
                }

                if (details is not { Score.PlayOutcome: PlayOutcome.Clear }
                    || details.Score.Player.Id != score.LeaderboardPlayerInfo.Id
                    || details.Leaderboard.Id != leaderboard.Id)
                    continue;

                var dbScore = await details.Score.MapAsync(playerId, difficultyId, details.ScoreStats,
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                if (await scoreAddOrUpdatePipeline.ImportAsync(dbScore, platformId, token) is not { } pipelineResult)
                    continue;

                foreach (var context in pipelineResult.ImpactedContextsWithPoints)
                {
                    await memberPointStatsPipeline.ExecuteAsync(playerId, context, token);
                    await memberAchievementStatsPipeline.ExecuteAsync(playerId, context.GuildId, context.Id, token);
                }
            }

            await Task.Delay(_reconnectAfter, token);
        } while (!token.IsCancellationRequested);
    }
}