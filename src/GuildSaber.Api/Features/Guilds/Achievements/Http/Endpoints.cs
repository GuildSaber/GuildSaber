using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;

namespace GuildSaber.Api.Features.Guilds.Achievements.Http;

public class AchievementEndpoints : IEndpoints
{
    private const string GetAchievementForEditName = "GetAchievementForEdit";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("achievements")
            .WithTag("Achievements", description: "Achievements visible to the viewer.")
            .MapGet("/{achievementId}", GetAchievementViewAsync)
            .WithOptionalAuthentication()
            .WithName("GetAchievement")
            .WithSummary("Get an achievement.")
            .WithDescription("Returns 404 until the viewer earns a hidden achievement.");

        var group = endpoints.MapGroup("contexts/{contextId}/achievements")
            .WithTag("Context.Achievements", description: "Achievements within a context.");

        group.MapGet("/", GetAchievementsAsync)
            .WithOptionalAuthentication()
            .WithName("GetAchievements")
            .WithSummary("List achievements visible to the viewer.");

        group.MapPut("/{achievementId}/cover", UploadAchievementCoverAsync)
            .WithName("UploadAchievementCover")
            .WithSummary("Upload an achievement cover.")
            .WithDescription("Replace the cover with a square static PNG in the form field `file`.")
            .WithImageUpload()
            .RequireGuildPermission(EPermission.RankingTeam);

        const EPermission editor = EPermission.RankingTeam | EPermission.GuildLeader;

        group.MapGet("/{achievementId}/definition", GetAchievementForEditAsync)
            .WithNoStore()
            .RequireAnyGuildPermission(editor)
            .WithName(GetAchievementForEditName)
            .WithSummary("Get an achievement for editing.");

        group.MapPost("/", CreateAchievementAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("CreateAchievement")
            .WithExpensiveRequestLimit()
            .WithSummary("Create an achievement.")
            .WithDescription("Saves the definition and queues a background progress refresh after commit.")
            .ProducesValidationProblem();

        group.MapPut("/{achievementId}", UpdateAchievementAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("UpdateAchievement")
            .WithExpensiveRequestLimit()
            .WithSummary("Replace an achievement definition.")
            .WithDescription(
                "Retains the requirement type. Changes to qualification or rewards queue a background progress refresh.")
            .ProducesValidationProblem();

        group.MapDelete("/{achievementId}", DeleteAchievementAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("DeleteAchievement")
            .WithExpensiveRequestLimit()
            .WithSummary("Delete an achievement.")
            .WithDescription(
                "Returns the references that block deletion. Successful deletion clears personal pins and queues a progress refresh.")
            .Produces<AchievementDeletionConflict>(StatusCodes.Status409Conflict, "application/problem+json");
    }

    private static async Task<Results<NotFound, Results<NoContent, ProblemHttpResult>>> UploadAchievementCoverAsync(
        ContextId contextId, AchievementId achievementId, IFormFile file, ServerDbContext dbContext,
        AchievementStorage storage, CancellationToken token)
        => await dbContext.Achievements.AnyAsync(x => x.ContextId == contextId && x.Id == achievementId, token) switch
        {
            false => TypedResults.NotFound(),
            true => await file.WithValidatedImageAsync(
                SKEncodedImageFormat.Png, ImageUploadLimits.MaxIconDimension, (1, 1), (storage, achievementId),
                static (state, png, token) => state.storage.UploadCoverAsync(state.achievementId, png, token), token)
        };

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteAchievementAsync(
        ContextId contextId, AchievementId achievementId, AchievementService service, CancellationToken token)
        => AchievementMappers.ToDeletionResult(await service.DeleteAsync(contextId, achievementId, token));

    private static async Task<Results<CreatedAtRoute<AchievementEdit>, NotFound, ValidationProblem>>
        CreateAchievementAsync(
            ContextId contextId, SaveAchievement request, AchievementService service,
            CancellationToken token)
        => AchievementMappers.ToSaveResult(await service.CreateAsync(contextId, request, token), achievement =>
            TypedResults.CreatedAtRoute(achievement, GetAchievementForEditName,
                new { contextId, achievementId = achievement.Id }));

    private static async Task<Results<Ok<AchievementEdit>, NotFound, ValidationProblem>> UpdateAchievementAsync(
        ContextId contextId, AchievementId achievementId, SaveAchievement request,
        AchievementService service, CancellationToken token)
        => AchievementMappers.ToSaveResult(await service.UpdateAsync(contextId, achievementId, request, token),
            static achievement => TypedResults.Ok(achievement));

    private static async Task<Results<Ok<AchievementEdit>, NotFound>> GetAchievementForEditAsync(
        ContextId contextId, AchievementId achievementId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Achievements
                .Where(x => x.ContextId == contextId && x.Id == achievementId)
                .AsSplitQuery()
                .Select(x => x.MapEdit())
                .SingleOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                var achievement => TypedResults.Ok(achievement)
            };

    private static async Task<Results<Ok<AchievementView>, NotFound>> GetAchievementViewAsync(
        AchievementId achievementId, ServerDbContext dbContext, AchievementQueries queries, ClaimsPrincipal principal,
        CancellationToken token)
        => (await queries.ReadVisibleAsync(dbContext.Achievements.Where(x => x.Id == achievementId),
                principal.GetPlayerId(), token)).SingleOrDefault() switch
            {
                null => TypedResults.NotFound(),
                var achievement => TypedResults.Ok(achievement)
            };

    private static async Task<Results<Ok<AchievementView[]>, NotFound>> GetAchievementsAsync(
        ContextId contextId, ServerDbContext dbContext, AchievementQueries queries, ClaimsPrincipal principal,
        CancellationToken token)
        => await dbContext.Contexts.AnyAsync(x => x.Id == contextId, token)
            ? TypedResults.Ok(await queries.ReadVisibleAsync(
                dbContext.Achievements.Where(x => x.ContextId == contextId),
                principal.GetPlayerId(), token))
            : TypedResults.NotFound();
}