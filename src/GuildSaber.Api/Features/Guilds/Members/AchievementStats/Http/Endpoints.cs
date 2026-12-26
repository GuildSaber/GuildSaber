using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.CustomApiKey;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;

public class AchievementStatEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("contexts/{contextId}/members")
            .WithTag("Context.Members.AchievementProgress", description: "Member progress through achievement lines.");
        group.MapGet("/{playerId}/achievement-progress", GetMemberProgressAsync)
            .WithPlayerReadQueue()
            .WithOptionalAuthentication()
            .WithNoStore()
            .WithName("GetMemberAchievementProgress")
            .WithSummary("Get a member's main line and achievement profile progress.")
            .WithDescription(
                "Each displayed line contains the current and next checkpoints. Hidden details are based on the viewer's earned achievements.");

        group.MapGet("/{playerId}/achievement-progress/lines/{lineId}", GetLineProgressAsync)
            .WithPlayerReadQueue()
            .WithOptionalAuthentication()
            .WithNoStore()
            .WithName("GetMemberAchievementLineProgress")
            .WithSummary("Get every checkpoint in an achievement line with the member's progress.");

        group.MapGet("/{playerId}/achievement-progress/achievements/{achievementId}", GetAchievementProgressAsync)
            .WithPlayerReadQueue()
            .WithOptionalAuthentication()
            .WithNoStore()
            .WithName("GetMemberSingleAchievementProgress")
            .WithSummary("Get the member's progress for a visible achievement.");

        group.MapGet("/{playerId}/achievement-progress/achievements", GetAchievementsProgressAsync)
            .WithPlayerReadQueue()
            .WithOptionalAuthentication()
            .WithNoStore()
            .WithName("GetMemberAchievementsProgress")
            .WithSummary("Get the member's progress across visible achievements in a context.");

        group.MapGet("/@me/achievement-progress", GetCurrentMemberProgressAsync)
            .WithPlayerReadQueue()
            .RequireAuthorization()
            .WithNoStore()
            .WithName("GetCurrentMemberAchievementProgress")
            .WithSummary("Get your current and next achievement checkpoints.");

        group.MapGet("/@me/achievement-progress/discord", GetDiscordProgressAsync)
            .RequireAuthorization(policy => policy
                .AddAuthenticationSchemes(BasicAuthenticationDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser())
            .WithNoStore()
            .WithName("GetCurrentMemberDiscordAchievementProgress")
            .WithSummary("Get earned checkpoints and Discord role eligibility for the bot.")
            .WithDescription(
                "Requires the bot API key. Includes earned hidden achievements and all role bindings in the context.");
    }

    private static async Task<Results<Ok<DiscordAchievementProgress>, NotFound>> GetDiscordProgressAsync(
        ContextId contextId, ClaimsPrincipal principal, ServerDbContext dbContext, CancellationToken token)
    {
        var playerId = principal.GetPlayerId()!.Value;
        return await dbContext.ContextMembers
                .Where(member => member.ContextId == contextId && member.PlayerId == playerId)
                .AsSingleQuery()
                .Select(AchievementStatMappers.MapDiscordProgressExpression(dbContext))
                .SingleOrDefaultAsync(token) switch
            {
                null => TypedResults.NotFound(),
                var progress => TypedResults.Ok(progress)
            };
    }

    private static Task<Results<Ok<MemberAchievementProgress>, NotFound>> GetCurrentMemberProgressAsync(
        ContextId contextId, ClaimsPrincipal principal, MemberAchievementProgressService service,
        CancellationToken token)
        => GetMemberProgressAsync(contextId, principal.GetPlayerId()!.Value, principal, service, token);

    private static async Task<Results<Ok<MemberAchievementProgress>, NotFound>> GetMemberProgressAsync(
        ContextId contextId, PlayerId playerId, ClaimsPrincipal principal, MemberAchievementProgressService service,
        CancellationToken token)
        => await service.ReadAsync(contextId, playerId, principal.GetPlayerId(), token) is { } progress
            ? TypedResults.Ok(progress)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<LineProgressDetail>, NotFound>> GetLineProgressAsync(
        ContextId contextId, PlayerId playerId, AchievementLineId lineId, ClaimsPrincipal principal,
        MemberAchievementProgressService service, CancellationToken token)
        => await service.ReadLineAsync(contextId, playerId, lineId, principal.GetPlayerId(), token) is { } progress
            ? TypedResults.Ok(progress)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<CheckpointProgress.Visible>, NotFound>> GetAchievementProgressAsync(
        ContextId contextId, PlayerId playerId, AchievementId achievementId, ClaimsPrincipal principal,
        MemberAchievementProgressService service, CancellationToken token)
        => (await service.ReadAchievementsAsync(contextId, playerId, achievementId, principal.GetPlayerId(), token))
            ?.SingleOrDefault() is { } progress
                ? TypedResults.Ok(progress)
                : TypedResults.NotFound();

    private static async Task<Results<Ok<CheckpointProgress.Visible[]>, NotFound>> GetAchievementsProgressAsync(
        ContextId contextId, PlayerId playerId, ClaimsPrincipal principal, MemberAchievementProgressService service,
        CancellationToken token)
        => await service.ReadAchievementsAsync(contextId, playerId, null, principal.GetPlayerId(), token) is
            { } progress
            ? TypedResults.Ok(progress)
            : TypedResults.NotFound();
}