using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Transformers;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GuildSaber.Api.Features.Auth.Sessions.Http;

public class SessionEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth")
            .WithTag("Auth", description: "Authentication endpoints");

        group.MapPost("/logout", HandleLogoutAsync)
            .WithName("Logout")
            .WithSummary("Log out the current user by invalidating their session.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireSession();

        group.MapPost("/logout-all", HandleLogoutAllAsync)
            .WithName("LogoutAll")
            .WithSummary("Log out the current user from all sessions by invalidating all their sessions.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireSession();
    }

    private static async Task<NoContent> HandleLogoutAsync(
        HttpResponse response, ClaimsPrincipal principal, SessionService sessions, SessionCookieService cookies,
        CancellationToken token)
    {
        await sessions.InvalidateAsync(principal.GetSessionId()!.Value, token);
        cookies.Delete(response);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> HandleLogoutAllAsync(
        HttpResponse response, ClaimsPrincipal principal, SessionService sessions, SessionCookieService cookies,
        CancellationToken token)
    {
        await sessions.InvalidateAllAsync(principal.GetPlayerId()!.Value, token);
        cookies.Delete(response);
        return TypedResults.NoContent();
    }
}