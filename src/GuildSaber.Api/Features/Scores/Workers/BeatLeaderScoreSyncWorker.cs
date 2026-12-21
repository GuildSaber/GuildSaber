using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Errors;
using GuildSaber.Common.Services.BeatLeader.Models.Responses;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Mappers.BeatLeader;

namespace GuildSaber.Api.Features.Scores.Workers;

public class BeatLeaderScoreSyncWorker(
    BeatLeaderApi beatLeaderApi,
    BeatLeaderGeneralSocketStream beatLeaderGeneralSocketStream,
    IServiceScopeFactory serviceScopeFactory,
    ILogger<BeatLeaderScoreSyncWorker> logger)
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
            await foreach (var result in beatLeaderGeneralSocketStream.WithCancellation(token))
            {
                if (!result.TryGetValue(out var response, out var error))
                {
                    if (error is ClientWebSocketStreamError.DeserializationError invalid)
                    {
                        logger.LogWarning(invalid.Exception, "Skipping an invalid BeatLeader message");
                        continue;
                    }

                    logger.LogError("BeatLeader WebSocket error: {Error}", error);
                    break;
                }

                var platformId = response.BeatLeaderId.PlatformAccountId;

                if (await players.FindByPlatformAsync(dbContext, platformId, token) is not { } playerId)
                    continue;

                if (!(await PlayerScoresPipeline.GetSongDifficultyIdAsync(response.LeaderboardId, dbContext, token))
                    .TryGetValue(out var difficultyId)) continue;

                var dbScore = response switch
                {
                    GeneralSocketMessage<UploadedScore>(var upload) => await upload.MapAsync(playerId, difficultyId,
                        hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token),
                    GeneralSocketMessage<AcceptedScore>(var accepted) => await accepted.MapAsync<AcceptedScore>(
                        playerId, difficultyId,
                        await beatLeaderApi.FetchStatisticsForImportAsync(accepted.Id, logger, token),
                        hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token),
                    GeneralSocketMessage<RejectedScore>(var rejected) => await rejected.MapAsync<RejectedScore>(
                        playerId,
                        difficultyId,
                        await beatLeaderApi.FetchStatisticsForImportAsync(rejected.Id, logger, token),
                        hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token),
                    _ => throw new InvalidOperationException(
                        $"Unknown message type received from BeatLeader: {response.GetType().Name}")
                };

                if (await scoreAddOrUpdatePipeline.ImportAsync(dbScore, platformId, token)
                    is not { } pipelineResult)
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