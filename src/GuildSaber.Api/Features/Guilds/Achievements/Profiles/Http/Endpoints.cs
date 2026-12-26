using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Transformers;
using Microsoft.AspNetCore.Http.HttpResults;
using static GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http.AchievementProfileRequests;
using static GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http.AchievementProfileResponses;

namespace GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;

public class AchievementProfileEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("contexts/{contextId}")
            .WithTag("Context.AchievementProfiles", description: "Main lines and personal achievement displays.");
        const EPermission editor = EPermission.RankingTeam | EPermission.GuildLeader;

        group.MapGet("/achievement-configuration", GetConfigurationAsync)
            .WithNoStore()
            .RequireAnyGuildPermission(editor)
            .WithName("GetAchievementConfiguration")
            .WithSummary("Get the complete achievement configuration for editing.");

        group.MapGet("/achievement-profile", GetDefaultsAsync)
            .WithNoStore()
            .RequireAnyGuildPermission(editor)
            .WithName("GetAchievementProfileDefaults")
            .WithSummary("Get the main line and default profile items.");

        group.MapPut("/achievement-profile", SaveDefaultsAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("UpdateAchievementProfileDefaults")
            .WithSummary("Replace the main line and default profile items.")
            .ProducesValidationProblem();

        group.MapPut("/achievement-profile/main-line", ChangeMainLineAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("UpdateAchievementProfileMainLine")
            .WithSummary("Set or clear the context's main achievement line.")
            .WithDescription("Send the main line you last saw. If the requested line is already current, the operation "
                             + "succeeds. A different intervening change returns 409.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/achievement-profile/items", SaveDefaultItemsAsync)
            .RequireAnyGuildPermission(editor)
            .WithName("UpdateAchievementProfileDefaultItems")
            .WithSummary("Replace only the ordered default profile items.")
            .ProducesValidationProblem();

        var personal = group.MapGroup("/members/@me/achievement-profile")
            .RequireAuthorization();

        personal.MapGet("/", GetMemberAsync)
            .WithNoStore()
            .WithName("GetCurrentMemberAchievementProfile")
            .WithSummary("Get your effective achievement profile and whether it inherits the defaults.")
            .WithDescription("Items follow display order. Standalone achievements you cannot see are omitted.");

        personal.MapPut("/", SaveMemberAsync)
            .WithName("UpdateCurrentMemberAchievementProfile")
            .WithSummary("Replace your ordered achievement profile.")
            .WithDescription("Choose distinct items from the context's achievement lines and visible achievements. "
                             + "An empty list hides all optional items. The main line is unchanged.")
            .ProducesValidationProblem();

        personal.MapDelete("/", ResetMemberAsync)
            .WithName("ResetCurrentMemberAchievementProfile")
            .WithSummary("Restore the context default achievement profile.");
    }

    private static async Task<Results<Ok<AchievementProfileResponses.Configuration>, NotFound>> GetConfigurationAsync(
        ContextId contextId, AchievementProfileService service, CancellationToken token)
        => await service.ReadConfigurationAsync(contextId, token) switch
        {
            null => TypedResults.NotFound(),
            var configuration => TypedResults.Ok(configuration)
        };

    private static async Task<Results<Ok<Defaults>, NotFound>> GetDefaultsAsync(
        ContextId contextId, AchievementProfileService service, CancellationToken token)
        => await service.ReadDefaultsAsync(contextId, token) switch
        {
            null => TypedResults.NotFound(),
            var profile => TypedResults.Ok(profile)
        };

    private static async Task<Results<Ok<Defaults>, NotFound, ValidationProblem>> SaveDefaultsAsync(
        ContextId contextId, Defaults request, AchievementProfileService service, CancellationToken token)
        => AchievementMappers.ToSaveResult(await service.SaveDefaultsAsync(contextId, request, token),
            static saved => TypedResults.Ok(saved));

    private static async Task<Results<Ok<MainLine>, NotFound, ProblemHttpResult>> ChangeMainLineAsync(
        ContextId contextId, ChangeMainLine request, AchievementProfileService service, CancellationToken token)
        => (await service.ChangeMainLineAsync(contextId, request, token)).TryGetValue(out var saved, out var error)
            ? TypedResults.Ok(saved)
            : error switch
            {
                AchievementProfileService.MainLineError.NotFound => TypedResults.NotFound(),
                AchievementProfileService.MainLineError.Changed => TypedResults.Problem(
                    statusCode: StatusCodes.Status409Conflict, title: "Main line changed",
                    detail: "Another editor changed the main line. Review the current selection before retrying.")
            };

    private static async Task<Results<Ok<Selection>, NotFound, ValidationProblem>> SaveDefaultItemsAsync(
        ContextId contextId, Selection request, AchievementProfileService service, CancellationToken token)
        => AchievementMappers.ToSaveResult(await service.SaveDefaultItemsAsync(contextId, request, token),
            static saved => TypedResults.Ok(saved));

    private static async Task<Results<Ok<MemberProfile>, NotFound>> GetMemberAsync(
        ContextId contextId, ClaimsPrincipal principal, AchievementProfileService service, CancellationToken token)
    {
        var playerId = principal.GetPlayerId()!.Value;

        return await service.ReadEffectiveAsync(contextId, playerId, playerId, token) is { } profile
            ? TypedResults.Ok(profile)
            : TypedResults.NotFound();
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> SaveMemberAsync(
        ContextId contextId, ClaimsPrincipal principal, Selection request, AchievementProfileService service,
        CancellationToken token)
        => AchievementMappers.ToSaveResult(
            await service.SetMemberAsync(contextId, principal.GetPlayerId()!.Value, request, token),
            static _ => TypedResults.NoContent());

    private static async Task<Results<NoContent, NotFound>> ResetMemberAsync(
        ContextId contextId, ClaimsPrincipal principal, AchievementProfileService service, CancellationToken token)
        => (await service.SetMemberAsync(contextId, principal.GetPlayerId()!.Value, null, token)).IsSuccess
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
}