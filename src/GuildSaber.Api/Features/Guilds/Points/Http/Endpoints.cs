using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Points.Http.PointRequests;
using static GuildSaber.Api.Features.Guilds.Points.Http.PointResponses;

namespace GuildSaber.Api.Features.Guilds.Points.Http;

public sealed class PointEndpoints : IEndpoints
{
    private const string GetPointName = "GetGuildPoint";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("guilds/{guildId}/points")
            .WithTag("Guilds.Points", description: "Scoring units shared by contexts in a guild.");

        group.MapGet("/{pointId}", GetPointAsync)
            .WithName(GetPointName)
            .WithSummary("Get a guild point, its curves and the contexts that use it.");

        group.MapPost("/", CreatePointAsync)
            .WithName("CreateGuildPoint")
            .WithSummary("Create a guild point and attach it to the selected contexts.")
            .WithDescription("Only guild leaders and managers can create points. Each point starts with no "
                             + "modifier adjustments. All selected passes contribute to the total, weighted by "
                             + "0.95 for each place below the player's best pass. Existing scores and member "
                             + "progress refresh in the background. A duplicate name returns 409.")
            .WithExpensiveRequestLimit()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapPut("/{pointId}/contexts/{contextId}", AttachPointAsync)
            .WithName("AttachGuildPoint")
            .WithSummary("Attach an existing guild point to a context.")
            .WithDescription("Guild leaders and managers can add a point without changing its other contexts. "
                             + "Existing scores and member progress refresh in the new context only. "
                             + "Repeating the request returns 204 without queuing another refresh.")
            .WithExpensiveRequestLimit()
            .RequireGuildPermission(EPermission.GuildLeader);
    }

    private static async Task<Results<Ok<Point>, NotFound>> GetPointAsync(
        GuildId guildId, PointId pointId, ServerDbContext dbContext, CancellationToken token)
    {
        var point = await dbContext.Points
            .Where(x => x.GuildId == guildId && x.Id == pointId)
            .Select(x => x.Map(dbContext.Contexts
                .Where(context => context.GuildId == guildId && context.Points.Any(p => p.Id == x.Id))
                .OrderBy(context => context.Id)
                .Select(context => context.Id)
                .ToArray()))
            .SingleOrDefaultAsync(token);

        return point is null ? TypedResults.NotFound() : TypedResults.Ok(point);
    }

    private static async Task<Results<CreatedAtRoute<Point>, NotFound, ValidationProblem, ProblemHttpResult>>
        CreatePointAsync(GuildId guildId, CreatePoint request, PointService service, CancellationToken token)
        => (await service.CreateAsync(guildId, request, token)).TryGetValue(out var point, out var error)
            ? TypedResults.CreatedAtRoute(point, GetPointName, new { guildId, pointId = point.Id })
            : error switch
            {
                PointService.CreateError.NotFound => TypedResults.NotFound(),
                PointService.CreateError.Validation(var field, var message) =>
                    TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] }),
                PointService.CreateError.DuplicateName => TypedResults.Problem(
                    detail: "A point with this name already exists in this guild.",
                    statusCode: StatusCodes.Status409Conflict)
            };

    private static async Task<Results<NoContent, NotFound>> AttachPointAsync(
        GuildId guildId, PointId pointId, ContextId contextId, PointService service, CancellationToken token)
        => await service.AttachAsync(guildId, pointId, contextId, token)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
}