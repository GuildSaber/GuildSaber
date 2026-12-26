using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Players.Http.PlayerResponses;
using ServerPlayer = GuildSaber.Database.Models.Server.Players.Player;

namespace GuildSaber.Api.Features.Players.Http;

public class PlayerEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/players")
            .WithTag("Players", description: "Endpoints for managing players' ranked scores.");

        group.MapGet("/", GetPlayersAsync)
            .WithName("GetPlayers")
            .WithSummary("Get all players paginated")
            .WithDescription("Get all players in the server, with optional search and sorting.");

        group.MapGet("/{playerId}", GetPlayerAsync)
            .WithName("GetPlayer")
            .WithSummary("Get a player")
            .WithDescription("Get a specific player by their Id.");

        group.MapGet("/@me", GetPlayerAtMeAsync)
            .WithName("GetPlayerAtMe")
            .WithSummary("Get current player")
            .WithDescription("Get the current player information.")
            .RequireAuthorization();

        group.MapGet("/{playerId}/extended", GetPlayerExtendedAsync)
            .WithPlayerReadQueue()
            .WithName("GetPlayerExtended")
            .WithSummary("Get a player with extended information")
            .WithDescription("Get a specific player with extended information by their Id."
                             + " Which includes additional fields like guilds and permissions.")
            .WithOptionalAuthentication();

        group.MapGet("/@me/extended", GetPlayerExtendedAtMeAsync)
            .WithPlayerReadQueue()
            .WithName("GetPlayerExtendedAtMe")
            .WithSummary("Get current player with extended information")
            .WithDescription("Get the current player information alongside their guilds and permissions.")
            .WithNoStore()
            .RequireAuthorization();

        group.MapDelete("/{playerId}", DeletePlayerAsync)
            .WithName("DeletePlayer")
            .WithSummary("Delete a player")
            .WithDescription("Delete a specific player by their Id.")
            .RequireManager();

        group.MapGet("/lookup/discord/{discordId}", LookupPlayerIdByDiscordIdAsync)
            .WithName("LookupPlayerByDiscordId")
            .WithSummary("Lookup player ID by Discord ID")
            .WithDescription("Resolve a player's ID from their linked Discord account ID.");

        group.MapGet("/lookup/platform/{id}", LookupPlayerIdByPlatformAccountIdAsync)
            .WithPlayerReadQueue()
            .WithName("LookupPlayerByPlatformAccountId")
            .WithSummary("Look up a player by game platform ID")
            .WithDescription(
                "Resolve any linked Steam, Meta PC, BeatLeader Quest or native ScoreSaber ID to its owner. " +
                "This includes IDs used by BeatLeader or ScoreSaber that differ from the preferred platform ID.")
            .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    private static async Task<Results<Ok<Player>, NotFound>> GetPlayerAsync(
        PlayerId playerId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Players
                .Where(x => x.Id == playerId)
                .Select(x => x.Map())
                .FirstOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                { } player => TypedResults.Ok(player)
            };

    private static async Task<Results<Ok<Player>, NotFound>> GetPlayerAtMeAsync(
        ClaimsPrincipal principal, ServerDbContext dbContext, CancellationToken token)
        => await GetPlayerAsync(principal.GetPlayerId()!.Value, dbContext, token);

    private static async Task<Results<Ok<PlayerExtended>, NotFound>> GetPlayerExtendedAsync(
        PlayerId playerId, ClaimsPrincipal principal, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Players
                .Where(x => x.Id == playerId)
                .Select(PlayerMappers.MapPlayerExtendedExpression(principal.GetPlayerId()))
                .FirstOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                { } playerExtended => TypedResults.Ok(playerExtended)
            };

    private static async Task<Results<Ok<PlayerExtended>, NotFound>> GetPlayerExtendedAtMeAsync(
        ClaimsPrincipal principal, ServerDbContext dbContext, CancellationToken token)
        => await GetPlayerExtendedAsync(principal.GetPlayerId()!.Value, principal, dbContext, token);

    private static async Task<Ok<PagedList<Player>>> GetPlayersAsync(
        ServerDbContext dbContext,
        [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 10,
        string? search = null,
        PlayerRequests.EPlayerSorter sortBy = PlayerRequests.EPlayerSorter.CreationDate,
        EOrder order = EOrder.Desc,
        CancellationToken token = default)
    {
        var query = dbContext.Players.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x => EF.Functions.ILike(x.Info.Username, $"%{search}%"));

        return TypedResults.Ok(await query
            .ApplySortOrder(sortBy, order)
            .Select(x => x.Map())
            .ToPagedListAsync(page, pageSize, token));
    }

    private static async Task<Results<NoContent, NotFound>> DeletePlayerAsync(
        PlayerId playerId, PlayerDeletionPipeline pipeline, CancellationToken token)
        => await pipeline.ExecuteAsync(playerId, token)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();

    private static async Task<Results<Ok<PlayerId>, NotFound>> LookupPlayerIdByDiscordIdAsync(
        DiscordId discordId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Players.FindByDiscordAsync(discordId, token) is { } playerId
            ? TypedResults.Ok(playerId)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<PlayerId>, NotFound>> LookupPlayerIdByPlatformAccountIdAsync(
        PlatformAccountId id, PlatformPlayerLookup players, ServerDbContext dbContext, CancellationToken token)
        => await players.FindByPlatformAsync(dbContext, id, token) is { } playerId
            ? TypedResults.Ok(playerId)
            : TypedResults.NotFound();
}

public static class PlayerExtensions
{
    public static IQueryable<ServerPlayer> ApplySortOrder(
        this IQueryable<ServerPlayer> query, PlayerRequests.EPlayerSorter sortBy, EOrder order) => sortBy switch
    {
        PlayerRequests.EPlayerSorter.Id => query
            .OrderBy(order, x => x.Id),
        PlayerRequests.EPlayerSorter.CreationDate => query.OrderBy(order, x => x.Info.CreatedAt)
            .ThenBy(order, x => x.Id),
        _ => throw new ArgumentOutOfRangeException(nameof(sortBy), sortBy, null)
    };
}