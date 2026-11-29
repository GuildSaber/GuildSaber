using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineRequests;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;

namespace GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;

public class AchievementLineEndpoints : IEndpoints
{
    private const string GetLineDefinitionName = "GetAchievementLineDefinition";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("contexts/{contextId}/achievement-lines")
            .WithTag("Context.AchievementLines",
                description: "Ordered checkpoints for displaying achievement progress.");
        const EPermission editor = EPermission.RankingTeam | EPermission.GuildLeader;

        group.MapGet("/", GetLinesAsync)
            .WithName("GetAchievementLines")
            .WithSummary("List the achievement lines and main line.")
            .WithDescription("Set includeCheckpoints to include public checkpoint IDs in line order.");

        group.MapGet("/{lineId}", GetLineAsync)
            .WithOptionalAuthentication()
            .WithName("GetAchievementLine")
            .WithSummary("Get an achievement line with its ordered checkpoints.")
            .WithDescription(
                "Visible checkpoints include their achievement definition. Hidden checkpoints preserve position.");

        group.MapGet("/{lineId}/definition", GetDefinitionAsync)
            .WithNoStore()
            .RequireAnyGuildPermission(editor)
            .WithName(GetLineDefinitionName)
            .WithSummary("Get the ordered checkpoint IDs for editing.");

        group.MapPost("/", CreateAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("CreateAchievementLine")
            .WithSummary("Create an achievement line.")
            .ProducesValidationProblem();

        group.MapPut("/{lineId}", UpdateAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("UpdateAchievementLine")
            .WithSummary("Replace an achievement line's name and checkpoint order.")
            .ProducesValidationProblem();

        group.MapPut("/{lineId}/cover", UploadCoverAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("UploadAchievementLineCover")
            .WithSummary("Upload an achievement line cover.")
            .WithDescription("Replace the cover with a square static PNG in the form field `file`.")
            .WithImageUpload();

        group.MapDelete("/{lineId}", DeleteAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("DeleteAchievementLine")
            .WithSummary("Delete an achievement line.")
            .WithDescription(
                "Default profile items block deletion. Successful deletion also clears the main line selection and personal pins to the line.")
            .Produces<AchievementResponses.AchievementDeletionConflict>(StatusCodes.Status409Conflict,
                "application/problem+json");
    }

    private static async Task<Results<Ok<LineCatalog>, NotFound>> GetLinesAsync(
        ContextId contextId, [AsParameters] CatalogFilters filters, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Contexts
                .Where(x => x.Id == contextId)
                .Select(AchievementLineMappers.MapLineCatalogExpression(dbContext, filters.IncludeCheckpoints))
                .SingleOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                var catalog => TypedResults.Ok(catalog)
            };

    private static async Task<Results<Ok<Line>, NotFound>> GetLineAsync(
        ContextId contextId, AchievementLineId lineId, ClaimsPrincipal principal, ServerDbContext dbContext,
        AchievementQueries queries, CancellationToken token)
    {
        var line = await dbContext.AchievementLines
            .Where(x => x.ContextId == contextId && x.Id == lineId)
            .Select(x => x.Map())
            .SingleOrDefaultAsync(token);

        if (line is null)
            return TypedResults.NotFound();

        var visible = (await queries.ReadVisibleAsync(dbContext.Achievements.Where(x => x.ContextId == contextId
                && ((IEnumerable<AchievementId>)line.AchievementIds).Contains(x.Id)), principal.GetPlayerId(), token))
            .ToDictionary(x => x.Id);
        return TypedResults.Ok(new Line(
            Id: line.Id,
            Name: line.Name,
            Checkpoints: line.AchievementIds.Select<AchievementId, Checkpoint>(id =>
                visible.TryGetValue(id, out var achievement)
                    ? new Checkpoint.Visible(achievement)
                    : new Checkpoint.Hidden()).ToArray()));
    }

    private static async Task<Results<Ok<LineDefinition>, NotFound>> GetDefinitionAsync(
        ContextId contextId, AchievementLineId lineId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.AchievementLines
                .Where(x => x.ContextId == contextId && x.Id == lineId)
                .Select(x => x.Map())
                .SingleOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                var line => TypedResults.Ok(line)
            };

    private static async Task<Results<CreatedAtRoute<LineDefinition>, NotFound, ValidationProblem>> CreateAsync(
        ContextId contextId, Definition request, AchievementLineService service, CancellationToken token)
        => AchievementMappers.ToSaveResult(await service.SaveAsync(contextId, null, request, token), line =>
            TypedResults.CreatedAtRoute(line, GetLineDefinitionName, new { contextId, lineId = line.Id }));

    private static async Task<Results<Ok<LineDefinition>, NotFound, ValidationProblem>> UpdateAsync(
        ContextId contextId, AchievementLineId lineId, Definition request,
        AchievementLineService service, CancellationToken token)
        => AchievementMappers.ToSaveResult(await service.SaveAsync(contextId, lineId, request, token),
            static line => TypedResults.Ok(line));

    private static async Task<Results<NotFound, Results<NoContent, ProblemHttpResult>>> UploadCoverAsync(
        ContextId contextId, AchievementLineId lineId, IFormFile file, ServerDbContext dbContext,
        AchievementStorage storage, CancellationToken token)
        => await dbContext.AchievementLines.AnyAsync(x => x.ContextId == contextId && x.Id == lineId, token) switch
        {
            false => TypedResults.NotFound(),
            true => await file.WithValidatedImageAsync(
                SKEncodedImageFormat.Png, ImageUploadLimits.MaxIconDimension, (1, 1), (storage, lineId),
                static (state, png, token) => state.storage.UploadLineCoverAsync(state.lineId, png, token), token)
        };

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteAsync(
        ContextId contextId, AchievementLineId lineId, AchievementLineService service, CancellationToken token)
        => AchievementMappers.ToDeletionResult(await service.DeleteAsync(contextId, lineId, token));
}