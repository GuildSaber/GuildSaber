using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using ContextInfo = GuildSaber.Database.Models.Server.Guilds.ContextInfo;
using ServerGuild = GuildSaber.Database.Models.Server.Guilds.Guild;
using static GuildSaber.Api.Features.Guilds.Http.GuildRequests;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;
using IResult = Microsoft.AspNetCore.Http.IResult;

namespace GuildSaber.Api.Features.Guilds.Http;

public class GuildEndpoints : IEndpoints
{
    private const string GetGuildContextName = "GetGuildContext";
    private const string GetGuildName = "GetGuild";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/guilds")
            .WithTag("Guilds", description: "Endpoints for managing guilds in the server.");

        group.MapGet("/", GetGuildsAsync)
            .WithPlayerReadQueue()
            .CachePublicRead()
            .WithName("GetGuilds")
            .WithSummary("Get all guilds paginated")
            .WithDescription("Get all guilds in the server, with optional search and sorting.");

        group.MapPost("/", CreateGuildAsync)
            .WithName("CreateGuild")
            .WithSummary("Create a guild as the current player")
            .WithDescription("Create a guild as the current player using their player id from claims.")
            .Produces<Guild>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesValidationProblem()
            .RequireAuthorization();

        group.MapGet("/{guildId}", GetGuildAsync)
            .WithPlayerReadQueue()
            .CachePublicRead()
            .WithName(GetGuildName)
            .WithSummary("Get a guild")
            .WithDescription("Get a specific guild by its Id.");

        group.MapPut("/{guildId}/admission", SetGuildAdmissionAsync)
            .WithName("SetGuildAdmission")
            .WithSummary("Update the guild's admission rules.")
            .WithDescription("Only future joins and applications use these rules. Existing members and pending " +
                             "applications are unchanged. Returns 409 if the original settings have changed.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapGet("/{guildId}/extended", GetGuildExtendedAsync)
            .WithPlayerReadQueue()
            .CachePublicRead()
            .WithName("GetGuildExtended")
            .WithSummary("Get a guild with extended information")
            .WithDescription("Get a specific guild with extended information by its Id."
                             + " Which includes additional fields like categories and points.");

        group.MapGet("/by-discord-id/{discordGuildId}", GetGuildByDiscordIdAsync)
            .WithName("GetGuildByDiscordId")
            .WithSummary("Get a guild by Discord guild ID")
            .WithDescription("Get a specific guild by its Discord guild ID.");

        group.MapGet("/{guildId}/contexts/{contextId}", GetGuildContextAsync)
            .WithName(GetGuildContextName)
            .WithSummary("Get a context in a guild.");

        group.MapGet("/{guildId}/context-limit", GetContextLimitAsync)
            .WithName("GetContextLimit")
            .WithSummary("Get the guild's context count, limit and boost progress.")
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapPost("/{guildId}/contexts", CreateGuildContextAsync)
            .WithName("CreateGuildContext")
            .WithSummary("Create a context in a guild.")
            .WithDescription("Starts with the default context's members and points. Rankings, categories and "
                             + "achievements start empty. Enough guild boosts unlock a second context.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapPut("/{guildId}/contexts/{contextId}", UpdateGuildContextAsync)
            .WithName("UpdateGuildContext")
            .WithSummary("Replace a context's name and description.")
            .WithDescription(
                "Only the display information changes. Synced contexts keep their own names and descriptions.")
            .ProducesValidationProblem()
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapGet("/{guildId}/contexts/{contextId}/deletion-preview", GetContextDeletionPreviewAsync)
            .WithName("GetContextDeletionPreview")
            .WithSummary("Check what deleting a context would remove.")
            .WithDescription("Show the current name, deletion blockers and counts before asking for confirmation.")
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapDelete("/{guildId}/contexts/{contextId}", DeleteGuildContextAsync)
            .WithName("DeleteGuildContext")
            .WithExpensiveRequestLimit()
            .WithSummary("Permanently delete a non-default context.")
            .WithDescription("Disable sync first and confirm the exact current name. Deletes local memberships, "
                             + "rankings, categories, proposal history, achievements and progress. "
                             + "Guild memberships, point definitions and raw plays are preserved.")
            .ProducesValidationProblem()
            .Produces<ContextDeletionConflict>(StatusCodes.Status409Conflict, "application/problem+json")
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapGet("/{guildId}/context-sync", GetContextSyncAsync)
            .WithName("GetContextSync")
            .WithSummary("Get the guild's source and target contexts.")
            .WithDescription("Returns 204 when context sync is disabled.")
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapPut("/{guildId}/context-sync", SetContextSyncAsync)
            .WithName("SetContextSync")
            .WithExpensiveRequestLimit()
            .WithSummary("Sync categories and ranked maps to another context in the guild.")
            .WithDescription("The target must be empty or an unchanged copy of the source. Its categories and rankings "
                             + "become read-only. Achievements, members and points stay local to each context.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapDelete("/{guildId}/context-sync", DisableContextSyncAsync)
            .WithName("DisableContextSync")
            .WithSummary("Stop syncing and keep both contexts' rankings and categories.")
            .WithDescription("The source and target must match the current sync.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapDelete("/{guildId}/contexts/{contextId}/rankings", ClearContextRankingsAsync)
            .WithName("ClearContextRankings")
            .WithExpensiveRequestLimit()
            .WithSummary("Remove all ranked maps and categories in a context.")
            .WithDescription("Keeps proposal history, raw scores and achievements. Active sync or achievement "
                             + "references to ranked maps or categories block deletion.")
            .Produces<RankingsDeletionConflict>(StatusCodes.Status409Conflict, "application/problem+json")
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapPatch("/{guildId}", PatchGuildAsync)
            .WithName("PatchGuild")
            .WithSummary("Patch a guild")
            .WithDescription("Apply JSON Patch (RFC 6902). The guild ID and creation time are read-only. Only managers "
                             + "can change guild status or transfer a Discord server from another guild. "
                             + "A concurrent edit can return 409.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapPut("/{guildId}/logo", UploadGuildLogoAsync)
            .WithName("UploadGuildLogo")
            .WithSummary("Upload a guild logo")
            .WithDescription("Replace the guild logo using the form field `file`. Upload a square JPEG up to 2 MiB "
                             + $"and {ImageUploadLimits.MaxGuildImageDimension} pixels per side.")
            .WithImageUpload()
            .RequireGuildPermission(EPermission.GuildLeader);

        var (bannerWidth, bannerHeight) = ImageUploadLimits.GuildBannerAspectRatio;
        group.MapPut("/{guildId}/banner", UploadGuildBannerAsync)
            .WithName("UploadGuildBanner")
            .WithSummary("Upload a guild banner")
            .WithDescription("Replace the guild banner using the form field `file`. "
                             + $"Upload a {bannerWidth}:{bannerHeight} JPEG up to 2 MiB "
                             + $"and {ImageUploadLimits.MaxGuildImageDimension} pixels per side.")
            .WithImageUpload()
            .RequireGuildPermission(EPermission.GuildLeader);

        group.MapDelete("/{guildId}", DeleteGuildAsync)
            .WithName("DeleteGuild")
            .WithSummary("Delete a guild")
            .WithDescription("Delete a guild by its Id.")
            .RequireManager();

        group.MapGet("/lookup/discord/{discordGuildId}", LookupGuildIdByDiscordGuildIdAsync)
            .WithName("LookupGuildByDiscordGuildId")
            .WithSummary("Lookup guild ID by Discord guild ID")
            .WithDescription("Resolve a guild's ID from its linked Discord guild ID.");
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>>
        SetGuildAdmissionAsync(
            GuildId guildId, SetGuildAdmission request, ServerDbContext dbContext, CancellationToken token)
    {
        var errors = request.Requirements.GetValidationErrors().ToArray();
        if (errors.Length > 0) return TypedResults.ValidationProblem(errors);

        var expected = request.Expected.Map();
        var requirements = request.Requirements.Map();
        var guild = dbContext.Guilds.Where(x => x.Id == guildId);
        if (await guild.Where(x => x.Requirements == expected)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements, requirements), token) == 1)
            return TypedResults.NoContent();

        return await guild.AnyAsync(token)
            ? TypedResults.Problem(detail: "Admission rules changed. Reopen admission settings before editing again.",
                statusCode: StatusCodes.Status409Conflict)
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<GuildContext>, NotFound>> GetGuildContextAsync(
        GuildId guildId, ContextId contextId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Contexts
            .Where(x => x.GuildId == guildId && x.Id == contextId)
            .AsSplitQuery()
            .Select(GuildMappers.MapGuildContextExpression())
            .Cast<GuildContext?>()
            .SingleOrDefaultAsync(token) is { } context
            ? TypedResults.Ok(context)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<ContextLimit>, NotFound>> GetContextLimitAsync(
        GuildId guildId, GuildContextService service, CancellationToken token)
        => await service.GetLimitAsync(guildId, token) is { } limit
            ? TypedResults.Ok(limit)
            : TypedResults.NotFound();

    private static async Task<Results<CreatedAtRoute<GuildContext>, NotFound, ProblemHttpResult, ValidationProblem>>
        CreateGuildContextAsync(
            GuildId guildId, CreateContext request, GuildContextService service, CancellationToken token)
    {
        if (!ParseContextInfo(request.Name, request.Description).TryGetValue(out var info, out var errors))
            return TypedResults.ValidationProblem(errors);

        if (!(await service.CreateAsync(guildId, info, token)).TryGetValue(out var context, out var error))
            return error switch
            {
                GuildContextService.CreateError.NotFound => TypedResults.NotFound(),
                GuildContextService.CreateError.LimitReached(var limit) => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Context limit reached",
                    detail: limit.Current >= 2
                        ? "A guild can have at most two contexts."
                        : $"A second context requires {limit.RequiredBoostPoints} boost points. This guild has {limit.BoostPoints}.")
            };

        return TypedResults.CreatedAtRoute(context, GetGuildContextName, new { guildId, contextId = context.Id });
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateGuildContextAsync(
        GuildId guildId, ContextId contextId, UpdateContext request, ServerDbContext dbContext, CancellationToken token)
    {
        if (!ParseContextInfo(request.Name, request.Description).TryGetValue(out var info, out var errors))
            return TypedResults.ValidationProblem(errors);

        var updated = await dbContext.Contexts
            .Where(x => x.GuildId == guildId && x.Id == contextId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Info, info), token);

        return updated == 1 ? TypedResults.NoContent() : TypedResults.NotFound();
    }

    private static Result<ContextInfo, Dictionary<string, string[]>> ParseContextInfo(string name, string? description)
        => string.IsNullOrWhiteSpace(name)
            ? Failure<ContextInfo, Dictionary<string, string[]>>(new Dictionary<string, string[]>
            {
                ["name"] = ["Enter a context name."]
            })
            : Success<ContextInfo, Dictionary<string, string[]>>(
                new ContextInfo(name.Trim(), description?.Trim() ?? ""));

    private static async Task<Results<Ok<ContextDeletionPreview>, NotFound>> GetContextDeletionPreviewAsync(
        GuildId guildId, ContextId contextId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Contexts
            .Where(x => x.GuildId == guildId && x.Id == contextId)
            .Select(GuildMappers.MapContextDeletionPreview(dbContext.ContextSyncs))
            .SingleOrDefaultAsync(token) is { } preview
            ? TypedResults.Ok(preview)
            : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DeleteGuildContextAsync(
        GuildId guildId, ContextId contextId, [AsParameters] DeleteContextOptions options,
        GuildContextService service, CancellationToken token)
    {
        if (!(await service.DeleteAsync(guildId, contextId, options.ConfirmName, token)).TryGetError(out var error))
            return TypedResults.NoContent();

        return error switch
        {
            GuildContextService.DeleteError.NotFound => TypedResults.NotFound(),
            GuildContextService.DeleteError.DefaultContext => Conflict("default_context",
                "The default context cannot be deleted."),
            GuildContextService.DeleteError.NameMismatch => Conflict("context_name_mismatch",
                "Enter the exact current context name to confirm deletion."),
            GuildContextService.DeleteError.SyncActive(var sync) => Conflict("context_sync_active",
                "Disable context sync before deleting either context.", sync)
        };

        static ProblemHttpResult Conflict(string code, string detail, ContextSync? sync = null)
        {
            var extensions = new Dictionary<string, object?> { ["code"] = code };

            if (sync is not null) extensions["sync"] = sync;

            return TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, extensions: extensions);
        }
    }

    private static async Task<Results<Ok<ContextSync>, NoContent>> GetContextSyncAsync(
        GuildId guildId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.ContextSyncs.Where(x => x.GuildId == guildId)
            .Select(GuildMappers.MapContextSyncExpression)
            .SingleOrDefaultAsync(token) is { } sync
            ? TypedResults.Ok(sync)
            : TypedResults.NoContent();

    private static async Task<Results<ValidationProblem, Results<NoContent, NotFound, ProblemHttpResult>>>
        SetContextSyncAsync(
            GuildId guildId, SetContextSync request, ClaimsPrincipal user, ContextSyncService service,
            CancellationToken token)
    {
        if (request.SourceContextId == request.TargetContextId)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["targetContextId"] = ["Choose a different target context."]
            });

        return ToContextSyncResult(await service.EnableAsync(guildId, request.SourceContextId,
            request.TargetContextId, user.GetPlayerId()!.Value, token));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DisableContextSyncAsync(
        GuildId guildId, ContextId sourceContextId, ContextId targetContextId,
        ServerDbContext dbContext, CancellationToken token)
        => await dbContext.ContextSyncs.Where(x => x.GuildId == guildId && x.SourceContextId == sourceContextId
                                                                        && x.TargetContextId == targetContextId)
            .ExecuteDeleteAsync(token) > 0
            ? TypedResults.NoContent()
            : TypedResults.Problem("The sync settings have changed. Refresh and try again.",
                statusCode: StatusCodes.Status409Conflict);

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> ClearContextRankingsAsync(
        GuildId guildId, ContextId contextId, ContextSyncService service, CancellationToken token)
        => ToContextSyncResult(await service.ClearRankingsAsync(guildId, contextId, token));

    private static Results<NoContent, NotFound, ProblemHttpResult> ToContextSyncResult(
        UnitResult<ContextSyncService.WriteError> result)
        => result.TryGetError(out var error)
            ? error switch
            {
                ContextSyncService.WriteError.NotFound => TypedResults.NotFound(),
                ContextSyncService.WriteError.RankingsInUse(var ids) => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    detail: $"Remove category and ranked map references from achievement #{ids[0]} " +
                            (ids.Length == 1 ? "" : $"and {ids.Length - 1} more ") + "before clearing rankings.",
                    extensions: new Dictionary<string, object?> { ["achievementIds"] = ids }),
                ContextSyncService.WriteError.Conflict(var detail) => TypedResults.Problem(
                    detail, statusCode: StatusCodes.Status409Conflict,
                    extensions: new Dictionary<string, object?> { ["achievementIds"] = Array.Empty<AchievementId>() })
            }
            : TypedResults.NoContent();

    internal static ProblemHttpResult ReadOnlyTarget(Dictionary<string, object?>? extensions = null)
    {
        extensions ??= [];
        extensions["code"] = "context_sync_target";
        return TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Context sync is enabled",
            detail: "Edit categories and ranked maps in the source context, or disable context sync first.",
            extensions: extensions);
    }

    private static async Task<Results<NotFound, Results<NoContent, ProblemHttpResult>>> UploadGuildLogoAsync(
        GuildId guildId, IFormFile file, ServerDbContext dbContext, GuildStorage storage, CancellationToken token)
        => await dbContext.Guilds.AnyAsync(x => x.Id == guildId, token) switch
        {
            false => TypedResults.NotFound(),
            true => await file.WithValidatedImageAsync(
                SKEncodedImageFormat.Jpeg, ImageUploadLimits.MaxGuildImageDimension, (1, 1), (storage, guildId),
                static (state, jpeg, token) => state.storage.UploadLogoAsync(state.guildId, jpeg, token), token)
        };

    private static async Task<Results<NotFound, Results<NoContent, ProblemHttpResult>>> UploadGuildBannerAsync(
        GuildId guildId, IFormFile file, ServerDbContext dbContext, GuildStorage storage, CancellationToken token)
        => await dbContext.Guilds.AnyAsync(x => x.Id == guildId, token) switch
        {
            false => TypedResults.NotFound(),
            true => await file.WithValidatedImageAsync(
                SKEncodedImageFormat.Jpeg, ImageUploadLimits.MaxGuildImageDimension,
                ImageUploadLimits.GuildBannerAspectRatio, (storage, guildId),
                static (state, jpeg, token) => state.storage.UploadBannerAsync(state.guildId, jpeg, token), token)
        };

    private static async Task<Results<NoContent, NotFound>> DeleteGuildAsync(GuildId guildId, ServerDbContext dbContext)
    {
        var affectedRows = await dbContext.Guilds
            .Where(x => x.Id == guildId)
            .ExecuteDeleteAsync();

        return affectedRows > 0
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    private static async Task<Ok<PagedList<Guild>>> GetGuildsAsync(
        ServerDbContext dbContext,
        [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 10,
        [RegularExpression(@"[^\x00]*")] string? search = null,
        EGuildSorter sortBy = EGuildSorter.Popularity,
        EOrder order = EOrder.Desc, CancellationToken token = default)
    {
        var query = dbContext.Guilds.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x => EF.Functions.ILike(x.Info.Name, $"%{search}%"));

        return TypedResults.Ok(await query
            .ApplySortOrder(sortBy, order)
            .Select(GuildMappers.MapGuildExpression())
            .ToPagedListAsync(page, pageSize, token));
    }

    /// <inheritdoc cref="GuildService.CreateGuildAsync" />
    /// <remarks>
    /// This endpoint:
    /// <list type="bullet">
    ///     <item>Returns 201 CreatedAtRoute with guild when guild is created successfully</item>
    ///     <item>
    ///     Returns 401 Unauthorized when the player exceeds the maximum number of guilds they are leader for allowed
    ///     </item>
    ///     <item>Returns 400 Bad Request with validation details when input validation fails</item>
    ///     <item>Returns 400 Bad Request with validation details when guild creation requirements aren't met</item>
    /// </list>
    /// </remarks>
    private static async Task<IResult> CreateGuildAsync(
        CreateGuild request, ClaimsPrincipal principal, GuildService service, CancellationToken token)
        => principal.GetPlayerId() switch
        {
            null => TypedResults.Unauthorized(),
            var playerId => await service.CreateGuildAsync(playerId.Value, request, token) switch
            {
                GuildService.CreateResponse.Success(var guild) => TypedResults
                    .CreatedAtRoute(guild.Map(), GetGuildName, new { guildId = guild.Id.Value }),
                GuildService.CreateResponse.PlayerNotFound => throw new InvalidOperationException(
                    "Player ID not found in claims. Ensure the player is authenticated."),
                GuildService.CreateResponse.TooManyGuildsAsLeader(var currentCount, var maxCount) => TypedResults
                    .Problem(
                        $"You already are GuildLeader in {currentCount} guilds, which exceeds the maximum allowed of {maxCount}.",
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "Too many guilds"),
                GuildService.CreateResponse.ValidationFailure(var errors) => TypedResults
                    .ValidationProblem(
                        detail: "Failed to create guild due to validation errors.",
                        errors: errors),
                GuildService.CreateResponse.RequirementsFailure (var errors) => TypedResults
                    .ValidationProblem(
                        detail: "Failed to meet one or more guild creation requirements.",
                        errors: errors),
                _ => throw new InvalidOperationException("Unexpected response type from CreateGuildAsync.")
            }
        };

    private static async Task<Results<Ok<Guild>, NotFound>> GetGuildAsync(
        GuildId guildId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Guilds
                .Where(x => x.Id == guildId)
                .Select(GuildMappers.MapGuildExpression())
                .FirstOrDefaultAsync(token)
            switch
            {
                null => TypedResults.NotFound(),
                var guild => TypedResults.Ok(guild)
            };

    private static async Task<Results<Ok<GuildExtended>, NotFound>> GetGuildExtendedAsync(
        GuildId guildId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Guilds
                .AsSplitQuery()
                .Where(x => x.Id == guildId)
                .Select(GuildMappers.MapGuildExtendedExpression)
                .FirstOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                var guildExtended => TypedResults.Ok(guildExtended)
            };

    private static async Task<Results<Ok<Guild>, NotFound>> GetGuildByDiscordIdAsync(
        DiscordGuildId discordGuildId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Guilds
                .Where(x => x.DiscordInfo.MainDiscordGuildId == discordGuildId)
                .Select(GuildMappers.MapGuildExpression())
                .FirstOrDefaultAsync(token)
            switch
            {
                null => TypedResults.NotFound(),
                var guild => TypedResults.Ok(guild)
            };

    private static async Task<Results<Ok<GuildId>, NotFound>> LookupGuildIdByDiscordGuildIdAsync(
        DiscordGuildId discordGuildId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.Guilds
                .Where(x => x.DiscordInfo.MainDiscordGuildId == discordGuildId)
                .Select(x => (GuildId?)x.Id)
                .FirstOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                { } guildId => TypedResults.Ok(guildId)
            };

    private static async Task<Results<Ok<Guild>, NotFound, ValidationProblem, ProblemHttpResult>> PatchGuildAsync(
        GuildId guildId, [FromBody] JsonPatchDocument<Guild> patch, GuildService service, ClaimsPrincipal claims,
        CancellationToken token)
    {
        var manager = claims.IsManager();
        var permissions =
            new GuildService.PatchPermissions(CanChangeStatus: manager, CanTransferDiscordServer: manager);

        return (await service.PatchAsync(guildId, patch, permissions, token)).TryGetValue(out var guild, out var error)
            ? TypedResults.Ok(guild)
            : error switch
            {
                GuildService.PatchError.NotFound => TypedResults.NotFound(),
                GuildService.PatchError.Validation(var errors) => TypedResults.ValidationProblem(errors),
                GuildService.PatchError.Conflict(var detail) => TypedResults.Problem(
                    detail, statusCode: StatusCodes.Status409Conflict)
            };
    }
}

public static class GuildExtensions
{
    public static IQueryable<ServerGuild> ApplySortOrder(
        this IQueryable<ServerGuild> query, EGuildSorter sortBy, EOrder order) => sortBy switch
    {
        EGuildSorter.Id => query.OrderBy(order, guild => guild.Id),
        EGuildSorter.Name => query.OrderBy(order, guild => guild.Info.Name)
            .ThenBy(order, guild => guild.Id),
        EGuildSorter.Popularity => query.OrderBy(order, x => x.Status)
            .ThenBy(order,
                guild => guild.RankedScores.Count / Math.Max(1,
                    guild.Members.Count(member => MemberService.ActiveMember.Invoke(member))))
            .ThenBy(order, guild => guild.Id),
        EGuildSorter.CreationDate => query.OrderBy(order, guild => guild.Info.CreatedAt)
            .ThenBy(order, guild => guild.Id),
        EGuildSorter.MemberCount => query.OrderBy(order,
                guild => guild.Members.Count(member => MemberService.ActiveMember.Invoke(member)))
            .ThenBy(order, guild => guild.Id),
        EGuildSorter.MapCount => query.OrderBy(order, guild => guild.RankedMaps.Count)
            .ThenBy(order, guild => guild.Id),
        _ => throw new ArgumentOutOfRangeException(nameof(sortBy), sortBy, null)
    };
}