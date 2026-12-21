using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.LegacyGS.Pipelines;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Debug.Http;

public class DebugEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/debug")
            .WithTag("Debug", "Endpoints for debugging and testing purposes");

        group.MapPost("/import-old-gs-maps/{guildId}", ImportOldGuildSaberMapsBackgroundAsync)
            .WithName("ImportOldGuildSaberMapsBackground")
            .WithSummary("Import ranked maps from old GuildSaber")
            .WithDescription("Import ranked maps into the guild's default context. The import reuses categories by "
                             + "legacy ID or a unique exact name match and creates missing categories. "
                             + "A 202 response confirms that the import was queued.")
            .Produces<IResult>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireManager();

        group.MapPost("/copy-context-rankings/{sourceContextId}/{targetContextId}", CopyContextRankingsAsync)
            .WithName("CopyContextRankings")
            .WithSummary("Copy ranked maps and categories into another context.")
            .WithDescription("The contexts must belong to the same guild. The target must have no categories, ranked " +
                             "maps, or map request threads. The copy creates new category IDs and ranking history. " +
                             "Existing scores are evaluated using guild-wide verdicts and the target's rules " +
                             "in the background.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireManager();

        group.MapPost("/import-beatleader-scores/{playerId}", EnqueueBeatLeaderPlayerScoresImportAsync)
            .WithName("EnqueueBeatLeaderPlayerScoresImport")
            .WithSummary("Enqueue BeatLeader player scores import.")
            .WithDescription("Queues a background task to import all scores for the specified player from BeatLeader.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireManager();

        group.MapPost("/import-scoresaber-scores/{playerId}", EnqueueScoreSaberPlayerScoresImportAsync)
            .WithName("EnqueueScoreSaberPlayerScoresImport")
            .WithSummary("Enqueue ScoreSaber player scores import.")
            .WithDescription("Queues a background task to import all scores for the specified player from ScoreSaber.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireManager();

        group.MapPost("/remove-all-scores", async (ServerDbContext dbContext) =>
            {
                await dbContext.Scores.ExecuteDeleteAsync();
                return TypedResults.Ok();
            })
            .WithSummary("Remove all scores from the database.")
            .WithDescription("Deletes all ranked scores from the database. USE WITH CAUTION!")
            .RequireManager();

        group.MapPost("/remove-all-ranked-scores", async (ServerDbContext dbContext) =>
            {
                await dbContext.RankedScores.ExecuteDeleteAsync();
                return TypedResults.Ok();
            })
            .WithSummary("Remove all ranked scores from the database.")
            .WithDescription("Deletes all ranked scores from the database. USE WITH CAUTION!")
            .RequireManager();

        group.MapPost("/remove-all-ranked-maps", async (ServerDbContext dbContext) =>
            {
                await dbContext.RankedMaps.ExecuteDeleteAsync();
                return TypedResults.Ok();
            })
            .WithSummary("Remove all ranked maps from the database.")
            .WithDescription("Deletes all ranked maps from the database. USE WITH CAUTION!")
            .RequireManager();

        group.MapPost("/recalculate-member-points/{playerId}", RecalculateMemberPointStats)
            .WithSummary("Recalculate member points for a player.")
            .WithDescription("Recalculates member points for all contexts the player is a member of.")
            .RequireManager();

        group.MapPost("/recalculate-member-achievements/{playerId}", RecalculateMemberAchievementStats)
            .WithSummary("Recalculate member achievements for a player.")
            .WithDescription("Recalculates member achievements for all contexts the player is a member of.")
            .RequireManager();

        group.MapPost("/recalculate-player-scores/{playerId}", RecalculatePlayerScores)
            .WithSummary("Recalculate player scores.")
            .WithDescription("Recalculates all player scores for the specified player.")
            .RequireManager();

        group.MapPost("/recalculate-all-player-scores", RecalculateAllPlayerScores)
            .WithSummary("Recalculate all player scores.")
            .WithDescription("Recalculates all player scores for all players in the database. USE WITH CAUTION!")
            .RequireManager();

        group.MapPost("/refetch-all-player-scores-from-bl-and-scoresaber", RefetchAllPlayerScoresFromBLandSS)
            .WithSummary("Refetch all player scores from BeatLeader and ScoreSaber.")
            .WithDescription(
                "Refetches all player scores for all players in the database from BeatLeader and ScoreSaber. USE WITH CAUTION!")
            .RequireManager();

        group.MapPost("/import-all-admin-conf", ImportLegacyScoreVerdictsAsync)
            .WithSummary("Import legacy score approvals and refusals.")
            .WithDescription(
                "Queues a legacy verdict backfill for stored plays on confirmation maps in each guild's default context. Optionally limit the import by guild and player. Existing verdicts are preserved.")
            .RequireManager();

        group.MapPost("/delete-member-point-stats/{playerId}", async (PlayerId playerId, ServerDbContext dbContext) =>
            {
                await dbContext.MemberPointStats
                    .Where(x => x.PlayerId == playerId)
                    .ExecuteDeleteAsync();
                TypedResults.Ok();
            }).WithSummary("Delete all member point stats for a player.")
            .WithDescription("Deletes all member point stats for the specified player. USE WITH CAUTION!")
            .RequireManager();

        group.MapPost("/trigger-edit-ranked-map-pipeline/{rankedMapId}", TriggerEditMapPipeline)
            .WithSummary("Trigger the EditRankedMapPipeline for a specific ranked map.")
            .WithDescription("Triggers the EditRankedMapPipeline for the specified ranked map")
            .RequireManager();
    }

    private static async Task<Ok> RecalculatePlayerScores(
        PlayerId playerId, ServerDbContext dbContext,
        IBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory)
    {
        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

            await pipeline.RecalculatePlayerScoresAsync(playerId, token);
        });

        return TypedResults.Ok();
    }

    private static async Task<Ok> RecalculateAllPlayerScores(
        IHeavyBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory)
    {
        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            await using var dbContext = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

            await foreach (var playerId in dbContext.Players.Select(x => x.Id)
                               .AsAsyncEnumerable()
                               .WithCancellation(token))
                await pipeline.RecalculatePlayerScoresAsync(playerId, token);
        });

        return TypedResults.Ok();
    }

    private static async Task<Accepted> ImportLegacyScoreVerdictsAsync(
        IHeavyBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory,
        GuildId? guildId = null,
        PlayerId? playerId = null,
        CancellationToken cancellationToken = default)
    {
        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var pipeline = scope.ServiceProvider.GetRequiredService<LegacyGuildSaberScoreVerdictImportPipeline>();
            await pipeline.ExecuteAsync(guildId, playerId, token);
        }, cancellationToken);

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Ok> RefetchAllPlayerScoresFromBLandSS(
        IHeavyBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory,
        PlayerId? fromPlayerId = null)
    {
        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<DebugEndpoints>>();
            await using var dbContext = scope.ServiceProvider.GetRequiredService<ServerDbContext>();

            if (await dbContext.Players.MaxAsync(x => (PlayerId?)x.Id, token) is not { } lastPlayerId)
                return;

            var candidates = dbContext.Players.Where(x => x.Id >= (fromPlayerId ?? 0) && x.Id <= lastPlayerId);
            var remaining = candidates;
            while (true)
            {
                var players = await remaining
                    .OrderBy(x => x.Id)
                    .Select(x => new { x.Id, x.LinkedAccounts.BeatLeaderId, x.LinkedAccounts.ScoreSaberId })
                    .Take(128)
                    .ToArrayAsync(token);

                if (players.Length == 0) break;

                foreach (var player in players)
                {
                    if (player.BeatLeaderId is { } beatLeaderId)
                        await ImportAsync(player.Id, "BeatLeader",
                            pipeline => pipeline.ImportBeatLeaderScoresAsync(player.Id, beatLeaderId, token));

                    if (player.ScoreSaberId is { } scoreSaberId)
                        await ImportAsync(player.Id, "ScoreSaber",
                            pipeline => pipeline.ImportScoreSaberScoresAsync(player.Id, scoreSaberId, token));
                }

                var after = players[^1].Id;
                remaining = candidates.Where(x => x.Id > after);
            }

            async Task ImportAsync(PlayerId playerId, string provider, Func<PlayerScoresPipeline, Task> import)
            {
                await using var playerScope = serviceScopeFactory.CreateAsyncScope();

                try
                {
                    await import(playerScope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>());
                }
                catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    logger.LogError(e, "Error refetching {Provider} scores for player {PlayerId}", provider, playerId);
                }
            }
        });

        return TypedResults.Ok();
    }

    private static async Task<Ok> RecalculateMemberPointStats(
        PlayerId playerId,
        ServerDbContext dbContext,
        IBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory,
        CancellationToken token)
    {
        var contextsWithPoints = await dbContext.Contexts
            .Where(x => x.Points.Any() && x.ContextMembers.Any(member => member.PlayerId == playerId))
            .Include(x => x.Points)
            .ToListAsync(token);

        await taskQueue.QueueBackgroundWorkItemAsync(async workerToken =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var memberPointStatsPipeline = scope.ServiceProvider.GetRequiredService<MemberPointStatsPipeline>();

            foreach (var context in contextsWithPoints)
                await memberPointStatsPipeline.ExecuteAsync(playerId, context, workerToken);
        });

        return TypedResults.Ok();
    }

    private static async Task<Ok> RecalculateMemberAchievementStats(
        PlayerId playerId, ServerDbContext dbContext, IBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory, CancellationToken token)
    {
        var contexts = await dbContext.ContextMembers
            .Where(x => x.PlayerId == playerId)
            .Select(x => new { x.ContextId, x.GuildId })
            .ToArrayAsync(token);

        await taskQueue.QueueBackgroundWorkItemAsync(async workerToken =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var memberAchievementStatsPipeline = scope.ServiceProvider
                .GetRequiredService<MemberAchievementStatsPipeline>();

            foreach (var context in contexts)
                await memberAchievementStatsPipeline.ExecuteAsync(playerId, context.GuildId, context.ContextId,
                    workerToken);
        });

        return TypedResults.Ok();
    }

    public static async Task<Results<Accepted, ProblemHttpResult>>
        EnqueueBeatLeaderPlayerScoresImportAsync(
            PlayerId playerId,
            ServerDbContext dbContext,
            IBackgroundTaskQueue taskQueue,
            IServiceScopeFactory serviceScopeFactory,
            CancellationToken cancellationToken)
    {
        var player = await dbContext.Players
            .Where(x => x.Id == playerId)
            .Select(x => new { x.LinkedAccounts.BeatLeaderId })
            .FirstOrDefaultAsync(cancellationToken);

        if (player is null)
            return TypedResults.Problem($"Player with ID {playerId} not found.",
                statusCode: StatusCodes.Status404NotFound);

        if (player.BeatLeaderId is not { } beatLeaderId)
            return TypedResults.Problem("Player does not have a linked BeatLeader account.",
                statusCode: StatusCodes.Status422UnprocessableEntity);

        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();

            await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
                .ImportBeatLeaderScoresAsync(playerId, beatLeaderId, token);
        });

        return TypedResults.Accepted((string?)null);
    }

    public static async Task<Results<Accepted, ProblemHttpResult>>
        EnqueueScoreSaberPlayerScoresImportAsync(
            PlayerId playerId,
            ServerDbContext dbContext,
            IBackgroundTaskQueue taskQueue,
            IServiceScopeFactory serviceScopeFactory,
            CancellationToken cancellationToken)
    {
        var player = await dbContext.Players
            .Where(x => x.Id == playerId)
            .Select(x => new { x.LinkedAccounts.ScoreSaberId })
            .FirstOrDefaultAsync(cancellationToken);

        if (player is null)
            return TypedResults.Problem($"Player with ID {playerId} not found.",
                statusCode: StatusCodes.Status404NotFound);

        if (player.ScoreSaberId is not { } scoreSaberId)
            return TypedResults.Problem("Player does not have a linked ScoreSaber account.",
                statusCode: StatusCodes.Status422UnprocessableEntity);

        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();

            await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
                .ImportScoreSaberScoresAsync(playerId, scoreSaberId, token);
        });

        return TypedResults.Accepted((string?)null);
    }

    /// <summary>
    /// Imports ranked maps from the old GuildSaber system for a specific guild using a background task.
    /// </summary>
    /// <remarks>
    /// This endpoint queues a background task to import maps and returns immediately.
    /// The import process runs asynchronously and logs progress.
    /// Returns 202 Accepted when the import task is successfully queued.
    /// Returns 404 Not Found when the guild context doesn't exist.
    /// </remarks>
    private static async Task<Results<Accepted, NotFound<string>>> ImportOldGuildSaberMapsBackgroundAsync(
        GuildId guildId,
        ServerDbContext dbContext,
        IHeavyBackgroundTaskQueue taskQueue,
        IServiceScopeFactory serviceScopeFactory,
        CancellationToken cancellationToken)
    {
        var contextId = await dbContext.Contexts
            .Where(x => x.GuildId == guildId && x.Type == Context.EContextType.Default)
            .Select(x => (ContextId?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (contextId is null)
            return TypedResults.NotFound($"Default context for guild {guildId} not found.");

        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<LegacyGuildSaberMapImportPipeline>()
                .ExecuteAsync(guildId, contextId.Value, token);
        }, cancellationToken);

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Results<Ok<CopyContextRankingsPipeline.CopySummary>, NotFound, ProblemHttpResult>>
        CopyContextRankingsAsync(
            ContextId sourceContextId, ContextId targetContextId, CopyContextRankingsPipeline pipeline,
            ClaimsPrincipal user, IHeavyBackgroundTaskQueue taskQueue, IServiceScopeFactory scopeFactory,
            CancellationToken token)
    {
        if (!(await pipeline.ExecuteAsync(sourceContextId, targetContextId, user.GetPlayerId()!.Value, token))
            .TryGetValue(out var summary, out var error))
            return error switch
            {
                CopyContextRankingsPipeline.CopyError.ContextNotFound => TypedResults.NotFound(),
                CopyContextRankingsPipeline.CopyError.InvalidTarget => TypedResults.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    detail: "Choose two different contexts in the same guild."),
                CopyContextRankingsPipeline.CopyError.SyncActive => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    detail: "Disable context sync before copying rankings into this context."),
                CopyContextRankingsPipeline.CopyError.TargetNotEmpty => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    detail: "The target already has categories, ranked maps, or map request threads.")
            };

        await taskQueue.QueueBackgroundWorkItemAsync(async cancellationToken =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>()
                .RefreshScoresAsync(targetContextId, cancellationToken);
        }, CancellationToken.None);

        return TypedResults.Ok(summary);
    }

    private static async Task<Ok> TriggerEditMapPipeline(
        RankedMapId rankedMapId, IBackgroundTaskQueue taskQueue, IServiceScopeFactory serviceScopeFactory)
    {
        await taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<EditRankedMapPipeline>()
                .ExecuteAsync(rankedMapId, token: token);
        });

        return TypedResults.Ok();
    }
}