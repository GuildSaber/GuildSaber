using System.Reflection;
using GuildSaber.Api.Features.Scores.Jobs;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Features.Scores.Workers;
using GuildSaber.Api.Scheduling;

namespace GuildSaber.Api.Features.Scores;

public static class ScoresInstaller
{
    public static IServiceCollection AddScoresFeature(this IServiceCollection services)
    {
        if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
            services
                .AddHostedService<PendingMapRankWorker>()
                .AddHostedService<BeatLeaderScoreSyncWorker>()
                .AddHostedService<ScoreSaberScoreSyncWorker>();

        return services
            .AddScoped<HmdResolverService>()
            .AddScoped<ControllerResolverService>()
            .AddTransient<ScoreAddOrUpdatePipeline>()
            .AddTransient<ScoreDeletionPipeline>()
            .AddCronJob<RetryBeatLeaderScoreStatisticsJob>(
                "0 0 4 * * *", static (job, token) => job.DoWorkAsync(token));
    }
}