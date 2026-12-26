using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Database.Contexts.Server;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Scores.Workers;

internal sealed class PendingMapRankWorker(
    IServiceScopeFactory scopes,
    IOptions<ScoreImportSettings> settings,
    ILogger<PendingMapRankWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();

                await PendingMapRankPipeline.DrainAsync(db, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Could not update pending map ranks. Retrying after the next delay");
            }

            // An older instance may still enqueue a final import during a rolling switch back to inline ranks.
            var delay = settings.Value.DeferHistoryRanks ? TimeSpan.FromSeconds(2) : TimeSpan.FromMinutes(1);

            await Task.Delay(delay, stoppingToken);
        }
    }
}