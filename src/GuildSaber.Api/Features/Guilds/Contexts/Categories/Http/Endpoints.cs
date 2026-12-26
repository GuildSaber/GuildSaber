using System.ComponentModel.DataAnnotations;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using ServerCategoryInfo = GuildSaber.Database.Models.Server.Guilds.Contexts.Categories.CategoryInfo;
using static GuildSaber.Api.Features.Guilds.Contexts.Categories.Http.CategoryRequests;
using static GuildSaber.Api.Features.Guilds.Contexts.Categories.Http.CategoryResponses;
using AchievementDeletionConflict =
    GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses.AchievementDeletionConflict;

namespace GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;

public class CategoryEndpoints : IEndpoints
{
    public const string GetCategoryName = "GetCategory";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var categoriesGroup = endpoints.MapGroup("categories")
            .WithTag("Categories", description: "Endpoints for accessing categories in the server.");

        categoriesGroup.MapGet("/", GetCategoriesPaginatedAsync)
            .WithPlayerReadQueue()
            .WithName("GetCategoriesPaginated")
            .WithSummary("Get all categories paginated.")
            .WithDescription("Get all categories in the server.");

        categoriesGroup.MapGet("/{categoryId}", GetCategoryAsync)
            .WithName(GetCategoryName)
            .WithSummary("Get a category.")
            .WithDescription("Get a category in the server by its Id.");

        var guildsGroup = endpoints.MapGroup("guilds/{guildId}/categories")
            .WithTag("Guilds.Categories", description: "Endpoints for listing categories across a guild.");

        guildsGroup.MapGet("/", GetCategoriesFromGuildAsync)
            .WithPlayerReadQueue()
            .WithName("GetCategories")
            .WithSummary("Get all categories of a guild.")
            .WithDescription("Get all categories of a guild by guild id.");

        var contextGroup = endpoints.MapGroup("contexts/{contextId}/categories")
            .WithTag("Context.Categories", description: "Endpoints for managing categories in a context.");

        contextGroup.MapGet("/", GetCategoriesFromContextAsync)
            .WithPlayerReadQueue()
            .WithName("GetContextCategories")
            .WithSummary("Get all categories in a context.");

        contextGroup.MapPost("/", CreateContextCategoryAsync)
            .WithName("CreateCategory")
            .WithSummary("Create a category in a context.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyGuildPermission(EPermission.RankingTeam | EPermission.GuildLeader);

        contextGroup.MapPut("/{categoryId}", UpdateContextCategoryAsync)
            .WithName("UpdateCategory")
            .WithSummary("Update a category in a context.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyGuildPermission(EPermission.RankingTeam | EPermission.GuildLeader);

        contextGroup.MapPut("/{categoryId}/logo", UploadContextCategoryLogoAsync)
            .WithName("UploadCategoryLogo")
            .WithSummary("Upload a category logo.")
            .WithDescription("Replace the category logo using the form field `file`. Upload a square static PNG "
                             + $"up to 2 MiB and {ImageUploadLimits.MaxIconDimension} pixels per side.")
            .WithImageUpload()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyGuildPermission(EPermission.RankingTeam | EPermission.GuildLeader);

        contextGroup.MapDelete("/{categoryId}", DeleteContextCategoryAsync)
            .WithName("DeleteCategory")
            .WithSummary("Delete a category in a context.")
            .WithDescription(
                "Delete a category in the context. " +
                "Deletion returns a conflict if an achievement uses the category in a map pool, XP threshold, or completion reward. "
                +
                "Ranked-map category associations and category-specific member stats are removed. " +
                "Proposal history retains its category and achievement snapshots.")
            .Produces<AchievementDeletionConflict>(StatusCodes.Status409Conflict, "application/problem+json")
            .RequireAnyGuildPermission(EPermission.RankingTeam | EPermission.GuildLeader);
    }

    private static async Task<Results<Ok<Category>, NotFound>> GetCategoryAsync(
        CategoryId categoryId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Categories
                .Where(x => x.Id == categoryId)
                .Select(x => x.Map())
                .Cast<Category?>()
                .FirstOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                var category => TypedResults.Ok(category.Value)
            };

    private static async Task<Ok<PagedList<Category>>> GetCategoriesPaginatedAsync(
        ServerDbContext dbContext, [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 10,
        CancellationToken token = default)
        => TypedResults.Ok(await dbContext.Categories
            .OrderBy(x => x.Id)
            .Select(x => x.Map())
            .ToPagedListAsync(page, pageSize, token));

    private static async Task<Ok<Category[]>> GetCategoriesFromGuildAsync(
        GuildId guildId, ServerDbContext dbContext, CancellationToken token)
        => TypedResults.Ok(await dbContext.Categories
            .Where(x => x.GuildId == guildId)
            .OrderBy(x => x.Id)
            .Select(x => x.Map())
            .ToArrayAsync(token));

    private static async Task<Ok<Category[]>> GetCategoriesFromContextAsync(
        ContextId contextId, ServerDbContext dbContext, CancellationToken token)
        => TypedResults.Ok(await dbContext.Categories
            .Where(x => x.ContextId == contextId)
            .OrderBy(x => x.Id)
            .Select(x => x.Map())
            .ToArrayAsync(token));

    private static async Task<Results<CreatedAtRoute<Category>, NotFound, ValidationProblem, ProblemHttpResult>>
        CreateContextCategoryAsync(
            ContextId contextId, CreateCategory request, CategoryService service, CancellationToken token)
    {
        if (!ParseCategoryInfo(request.Name, request.Description).TryGetValue(out var info, out var errors))
            return TypedResults.ValidationProblem(errors);

        return (await service.SaveAsync(contextId, null, info, token)).TryGetValue(out var category, out var error)
            ? TypedResults.CreatedAtRoute(category.Map(), GetCategoryName, new { categoryId = category.Id })
            : error switch
            {
                CategoryService.SaveError.NotFound => TypedResults.NotFound(),
                CategoryService.SaveError.SyncTarget => GuildEndpoints.ReadOnlyTarget()
            };
    }

    private static async Task<Results<Ok<Category>, NotFound, ValidationProblem, ProblemHttpResult>>
        UpdateContextCategoryAsync(
            ContextId contextId, CategoryId categoryId, UpdateCategory request,
            CategoryService service, CancellationToken token)
    {
        if (!ParseCategoryInfo(request.Name, request.Description).TryGetValue(out var info, out var errors))
            return TypedResults.ValidationProblem(errors);

        return (await service.SaveAsync(contextId, categoryId, info, token)).TryGetValue(out var category,
            out var error)
            ? TypedResults.Ok(category.Map())
            : error switch
            {
                CategoryService.SaveError.NotFound => TypedResults.NotFound(),
                CategoryService.SaveError.SyncTarget => GuildEndpoints.ReadOnlyTarget()
            };
    }

    private static Result<ServerCategoryInfo, Dictionary<string, string[]>> ParseCategoryInfo(
        string name, string description)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Name_2_50.TryCreate(name).TryGetValue(out var categoryName, out var nameError))
            errors["name"] = [nameError];
        if (!Description.TryCreate(description).TryGetValue(out var categoryDescription, out var descriptionError))
            errors["description"] = [descriptionError];

        return errors.Count == 0
            ? Success<ServerCategoryInfo, Dictionary<string, string[]>>(new ServerCategoryInfo(categoryName,
                categoryDescription))
            : Failure<ServerCategoryInfo, Dictionary<string, string[]>>(errors);
    }

    private static Task<Results<NotFound, ProblemHttpResult, Results<NoContent, ProblemHttpResult>>>
        UploadContextCategoryLogoAsync(
            ContextId contextId, CategoryId categoryId, IFormFile file, ServerDbContext dbContext,
            CategoryService service, CancellationToken token)
        => service.WithLogoLockAsync(contextId, categoryId, (contextId, categoryId, file, dbContext, service),
            static (state, token) => UploadLogoUnderLockAsync(
                state.contextId, state.categoryId, state.file, state.dbContext, state.service, token), token);

    private static async Task<Results<NotFound, ProblemHttpResult, Results<NoContent, ProblemHttpResult>>>
        UploadLogoUnderLockAsync(
            ContextId contextId, CategoryId categoryId, IFormFile file, ServerDbContext dbContext,
            CategoryService service, CancellationToken token)
    {
        if (!await dbContext.Categories.AnyAsync(x => x.ContextId == contextId && x.Id == categoryId, token))
            return TypedResults.NotFound();

        if (await dbContext.ContextSyncs.AnyAsync(x => x.TargetContextId == contextId, token))
            return GuildEndpoints.ReadOnlyTarget();

        return await file.WithValidatedImageAsync(
            SKEncodedImageFormat.Png, ImageUploadLimits.MaxIconDimension, (1, 1), (service, contextId, categoryId),
            static (state, png, token) => state.service.UploadLogoAsync(state.contextId, state.categoryId, png, token),
            token);
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteContextCategoryAsync(
        ContextId contextId, CategoryId categoryId, AchievementService achievements, CancellationToken token)
        => AchievementMappers.ToDeletionResult(await achievements.DeleteCategoryAsync(contextId, categoryId, token));
}