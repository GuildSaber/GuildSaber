using GuildSaber.Api.Features.LegacyGS.Pipelines;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.LegacyGS.Jobs;

public class ImportLegacyGuildSaberMapsJob(
    IServiceScopeFactory scopeFactory,
    ILogger<ImportLegacyGuildSaberMapsJob> logger)
{
    private readonly record struct ImportTarget(GuildId GuildId, ContextId ContextId);

    public async Task DoWorkAsync(CancellationToken token)
    {
        logger.LogInformation("Starting legacy GuildSaber map import job.");

        ImportTarget[] targets;
        using (var _ = scopeFactory.CreateScope())
        {
            targets = await _.ServiceProvider.GetRequiredService<ServerDbContext>().Contexts
                .Where(x => x.Type == Context.EContextType.Default)
                .Select(x => new ImportTarget(x.GuildId, x.Id))
                .ToArrayAsync(token);
        }

        foreach (var target in targets)
        {
            // Creating a different scope for each execution to isolate clearly the DbContext instances.
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<LegacyGuildSaberMapImportPipeline>()
                .ExecuteAsync(target.GuildId, target.ContextId, token);
        }

        logger.LogInformation("Finished legacy GuildSaber map import job.");
    }
}