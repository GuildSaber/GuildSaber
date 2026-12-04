using GuildSaber.Api.Features.Scores.Jobs;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Features.Scores.Workers;
using GuildSaber.Api.Scheduling;

namespace GuildSaber.Api.Features.Scores;

public static class ScoresInstaller
{
    public static IServiceCollection AddScoresFeature(this IServiceCollection services) => services
        .AddScoped<HmdResolverService>()
        .AddScoped<ControllerResolverService>()
        .AddTransient<ScoreAddOrUpdatePipeline>()
        .AddTransient<ScoreDeletionPipeline>()
        .AddHostedService<BeatLeaderScoreSyncWorker>()
        .AddCronJob<RetryBeatLeaderScoreStatisticsJob>(
            "0 0 4 * * *", static (job, token) => job.DoWorkAsync(token));
}