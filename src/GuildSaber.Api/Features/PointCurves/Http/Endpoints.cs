using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Transformers;
using Microsoft.AspNetCore.Http.HttpResults;
using static GuildSaber.Api.Features.PointCurves.Http.PointCurveRequests;
using static GuildSaber.Api.Features.PointCurves.Http.PointCurveResponses;
using PreviewRequest = GuildSaber.Api.Features.PointCurves.Http.PointCurveRequests.Preview;
using PreviewResponse = GuildSaber.Api.Features.PointCurves.Http.PointCurveResponses.Preview;

namespace GuildSaber.Api.Features.PointCurves.Http;

public sealed class PointCurveEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        const string description = "Guild point settings and accuracy bonus curves for ranked maps.";
        const EPermission editor = EPermission.RankingTeam | EPermission.GuildLeader;
        var settings = endpoints.MapGroup("guilds/{guildId}/points/{pointId}/curve-settings")
            .WithTag("PointCurves", description);

        settings.MapGet("", GetSettingsAsync)
            .WithName("GetPointCurveSettings")
            .WithSummary("Get a point's shared curves, bonus ratio and map curve policy.");

        settings.MapPut("", UpdateSettingsAsync)
            .WithName("UpdatePointCurveSettings")
            .WithSummary("Replace a guild point's curve settings.")
            .WithDescription("Applies to all contexts using this point and queues a score refresh. Changing the "
                             + "policy or runner-up rewards clears existing map overrides.")
            .WithExpensiveRequestLimit()
            .ProducesValidationProblem()
            .RequireAnyGuildPermission(editor);

        var curves = endpoints.MapGroup("contexts/{contextId}/ranked-maps/{rankedMapId}/points/{pointId}/curve")
            .WithTag("PointCurves", description);

        curves.MapGet("", GetAsync)
            .WithName("GetMapPointCurve")
            .WithSummary("Get the effective accuracy bonus curve for a ranked map.")
            .WithDescription("Returns the shared curve when the map has no override.");

        curves.MapPut("", PutAsync)
            .WithName("PutMapPointCurve")
            .WithSummary("Publish an accuracy bonus curve for a ranked map.")
            .WithDescription("A changed override queues a score refresh. A read-only policy returns 409 with "
                             + "code curve_read_only.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyGuildPermission(editor);

        curves.MapDelete("", DeleteAsync)
            .WithName("DeleteMapPointCurve")
            .WithSummary("Remove a map override and return the shared curve.")
            .WithDescription("Removing an override queues a score refresh. A read-only policy returns 409 with "
                             + "code curve_read_only.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyGuildPermission(editor);

        curves.MapPost("/preview", PreviewAsync)
            .WithName("PreviewMapPointCurve")
            .WithSummary("Preview accuracy bonuses and raw points without publishing a curve.")
            .WithOptionalAuthentication()
            .WithExpensiveRequestLimit()
            .ProducesValidationProblem();
    }

    private static async Task<Results<Ok<Settings>, NotFound>> GetSettingsAsync(
        GuildId guildId, PointId pointId, PointCurveService service, CancellationToken token)
        => (await service.GetSettingsAsync(guildId, pointId, token)).TryGetValue(out var settings)
            ? TypedResults.Ok(settings)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<Settings>, NotFound, ValidationProblem>> UpdateSettingsAsync(
        GuildId guildId, PointId pointId, UpdateSettings request, PointCurveService service, CancellationToken token)
        => MapValidated(await service.UpdateSettingsAsync(guildId, pointId, request, token));

    private static async Task<Results<Ok<Curve>, NotFound>> GetAsync(
        ContextId contextId, RankedMapId rankedMapId, PointId pointId, PointCurveService service,
        CancellationToken token)
        => (await service.GetAsync(contextId, rankedMapId, pointId, token)).TryGetValue(out var curve)
            ? TypedResults.Ok(curve)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<Curve>, NotFound, ValidationProblem, ProblemHttpResult>> PutAsync(
        ContextId contextId, RankedMapId rankedMapId, PointId pointId, PutCurve request,
        PointCurveService service, CancellationToken token)
        => (await service.PutAsync(contextId, rankedMapId, pointId, request, token))
            .TryGetValue(out var curve, out var error)
                ? TypedResults.Ok(curve)
                : error switch
                {
                    PointCurveError.NotFound => TypedResults.NotFound(),
                    PointCurveError.ReadOnly(var message) => ReadOnlyConflict(message),
                    PointCurveError.Validation(var field, var message) => Invalid(field, message)
                };

    private static async Task<Results<Ok<Curve>, NotFound, ProblemHttpResult>> DeleteAsync(
        ContextId contextId, RankedMapId rankedMapId, PointId pointId, PointCurveService service,
        CancellationToken token)
        => (await service.DeleteAsync(contextId, rankedMapId, pointId, token))
            .TryGetValue(out var curve, out var error)
                ? TypedResults.Ok(curve)
                : error is PointCurveError.ReadOnly(var message)
                    ? ReadOnlyConflict(message)
                    : TypedResults.NotFound();

    private static async Task<Results<Ok<PreviewResponse>, NotFound, ValidationProblem>> PreviewAsync(
        ContextId contextId, RankedMapId rankedMapId, PointId pointId, PreviewRequest request,
        PointCurveService service, CancellationToken token)
        => MapValidated(await service.PreviewAsync(contextId, rankedMapId, pointId, request, token));

    private static Results<Ok<T>, NotFound, ValidationProblem> MapValidated<T>(Result<T, PointCurveError> result)
        => result.TryGetValue(out var value, out var error)
            ? TypedResults.Ok(value)
            : error is PointCurveError.Validation(var field, var message)
                ? Invalid(field, message)
                : TypedResults.NotFound();

    private static ValidationProblem Invalid(string field, string message)
        => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static ProblemHttpResult ReadOnlyConflict(string message)
        => TypedResults.Problem(message, statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["code"] = "curve_read_only" });
}