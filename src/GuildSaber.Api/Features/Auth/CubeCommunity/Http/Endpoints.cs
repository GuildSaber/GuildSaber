using System.Security.Claims;
using System.Web;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using static GuildSaber.Api.Features.Auth.CubeCommunity.CubeCommunitySignInService;
using static GuildSaber.Api.Features.Auth.CubeCommunity.Http.CubeCommunityRequests;

namespace GuildSaber.Api.Features.Auth.CubeCommunity.Http;

public class CubeCommunityEndpoints : IEndpoints
{
    private const string CallbackName = "CubeCommunityCallback";
    private const string LinkCallbackName = "CubeCommunityLinkCallback";

    private const string ConflictDescription =
        "Account conflicts return HTTP 409 with code account_conflict, a reason code and guidance in detail. " +
        "Website redirects carry the status, error and reason codes.";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/auth")
            .WithSignInLimit()
            .WithTag("Auth", description: "Authentication endpoints");

        group.MapGet("/login/cc", HandleLogin)
            .WithName("CubeCommunityLogin")
            .WithSummary("Sign in with Cube Community")
            .WithDescription("Sign in or create a player with a verified BeatLeader or ScoreSaber account.")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/link/cc", HandleLink)
            .WithName("CubeCommunityLink")
            .WithSummary("Refresh linked accounts through Cube Community")
            .WithDescription("Verify the current player's accounts without creating a new GuildSaber session.")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireSession();

        group.MapGet("/callback/cc", HandleCallbackAsync)
            .WithName(CallbackName)
            .WithSummary("Finish signing in with Cube Community")
            .WithDescription(ConflictDescription)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/callback/link/cc", HandleLinkCallbackAsync)
            .WithName(LinkCallbackName)
            .WithMetadata(new SessionChallenge(HandleExpiredRefreshAsync))
            .WithSummary("Finish refreshing the current player's linked accounts")
            .WithDescription(ConflictDescription)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireSession();
    }

    private static Results<ChallengeHttpResult, ProblemHttpResult> HandleLogin(
        LinkGenerator links, OriginPolicy origins, [AsParameters] ChallengeOptions options)
        => Challenge(links, origins, options.ReturnUrl, refresh: null);

    private static Results<ChallengeHttpResult, ProblemHttpResult> HandleLink(
        ClaimsPrincipal principal, LinkGenerator links, OriginPolicy origins, [AsParameters] ChallengeOptions options)
        => Challenge(links, origins, options.ReturnUrl, GetSession(principal));

    private static Results<ChallengeHttpResult, ProblemHttpResult> Challenge(
        LinkGenerator links, OriginPolicy origins, string? returnUrl, RefreshSession? refresh)
    {
        if (returnUrl is not null && !origins.IsAllowed(returnUrl))
            return TypedResults.Problem("Invalid return URL.", statusCode: StatusCodes.Status400BadRequest);

        var properties = new AuthenticationProperties
        {
            RedirectUri = links.GetPathByName(refresh is null ? CallbackName : LinkCallbackName)
        };

        properties.SetString("ticket", UuidV7.Create().ToString());
        properties.SetString("returnUrl", returnUrl);
        if (refresh is { } session)
        {
            properties.SetString("player", session.PlayerId.ToString());
            properties.SetString("session", session.SessionId.ToString());
        }

        return TypedResults.Challenge(properties, [CubeCommunityDefaults.AuthenticationScheme]);
    }

    private static Task<Results<NoContent, RedirectHttpResult, ProblemHttpResult>> HandleCallbackAsync(
        HttpContext httpContext, CubeCommunitySignInService signIn, OriginPolicy origins)
        => CompleteAsync(httpContext, signIn, origins, refresh: null);

    private static Task<Results<NoContent, RedirectHttpResult, ProblemHttpResult>> HandleLinkCallbackAsync(
        HttpContext httpContext, CubeCommunitySignInService signIn, OriginPolicy origins, ClaimsPrincipal principal)
        => CompleteAsync(httpContext, signIn, origins, GetSession(principal));

    private static RefreshSession GetSession(ClaimsPrincipal principal)
        => new(principal.GetPlayerId()!.Value, principal.GetSessionId()!.Value);

    private static async Task<Results<NoContent, RedirectHttpResult, ProblemHttpResult>> CompleteAsync(
        HttpContext httpContext, CubeCommunitySignInService signIn, OriginPolicy origins, RefreshSession? refresh)
    {
        var ticket = await httpContext.AuthenticateAsync(CubeCommunityDefaults.CookieScheme);

        await httpContext.SignOutAsync(CubeCommunityDefaults.CookieScheme);
        if (ticket is not
            {
                Succeeded: true, Principal: { } principal,
                Properties: { IssuedUtc: { } issuedAt, ExpiresUtc: { } expiresAt } properties
            } || !UuidV7.TryParse(properties.GetString("ticket")).TryGetValue(out var ticketId))
            return MapSignInError(new SignInError.InvalidIdentity());

        var returnUrl = properties.GetString("returnUrl");

        if (returnUrl is not null && !origins.IsAllowed(returnUrl))
            return TypedResults.Problem("Invalid return URL.", statusCode: StatusCodes.Status400BadRequest);

        var result = properties.GetString("session") == refresh?.SessionId.ToString()
                     && properties.GetString("player") == refresh?.PlayerId.ToString()
            ? await CubeCommunityCallbackPipeline(httpContext, signIn, principal,
                new SignInTicket(ticketId, issuedAt, expiresAt), refresh)
            : Failure(MapSignInError(new SignInError.SessionChanged()));

        if (returnUrl is not null)
            return BuildCallbackRedirect(result, refresh is null ? "auth" : "ccLink", returnUrl);

        return result.Match(
            onSuccess: () => (Results<NoContent, RedirectHttpResult, ProblemHttpResult>)TypedResults.NoContent(),
            onFailure: error => (Results<NoContent, RedirectHttpResult, ProblemHttpResult>)error);
    }

    private static Task<UnitResult<ProblemHttpResult>> CubeCommunityCallbackPipeline(
        HttpContext httpContext, CubeCommunitySignInService signIn, ClaimsPrincipal principal, SignInTicket ticket,
        RefreshSession? refresh)
        => CubeCommunityIdentity.TryParse(principal)
            .Bind(identity
                => signIn.SignInAsync(identity, ticket, refresh, httpContext, httpContext.RequestAborted))
            .MapError(MapSignInError);

    private static ProblemHttpResult MapSignInError(SignInError error) => error switch
    {
        SignInError.GameAccountRequired => TypedResults.Problem("game_account_required",
            statusCode: StatusCodes.Status422UnprocessableEntity),
        SignInError.GameAccountInUse => AccountConflict("game_account_in_use",
            "One of your game accounts is already linked to another GuildSaber profile."),
        SignInError.ProfileMismatch => AccountConflict("profile_mismatch",
            "The Cube Community account you used does not match your current GuildSaber profile."),
        SignInError.ConflictingLinks => AccountConflict("conflicting_links",
            "Cube Community returned different IDs for the same linked service."),
        SignInError.AccountChanged => AccountConflict("account_changed",
            "Your account links changed while GuildSaber was verifying them."),
        SignInError.SessionChanged => TypedResults.Problem("session_changed",
            statusCode: StatusCodes.Status401Unauthorized),
        SignInError.RegistrationDisabled => TypedResults.Problem("registration_disabled",
            statusCode: StatusCodes.Status403Forbidden),
        SignInError.TooManySessions => TypedResults.Problem("too_many_sessions",
            statusCode: StatusCodes.Status429TooManyRequests),
        SignInError.InvalidIdentity => TypedResults.Problem("authentication_failed",
            statusCode: StatusCodes.Status401Unauthorized)
    };

    private static ProblemHttpResult AccountConflict(string reason, string detail)
        => TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Account conflict",
            detail: $"{detail} Contact a GuildSaber manager to resolve this conflict.",
            extensions: new Dictionary<string, object?> { ["code"] = "account_conflict", ["reason"] = reason });

    internal static Task HandleRemoteFailureAsync(RemoteFailureContext context)
    {
        context.HandleResponse();
        return FinishFailureAsync(context.HttpContext, context.Properties, "authentication_failed");
    }

    private static async Task HandleExpiredRefreshAsync(HttpContext context)
    {
        var ticket = await context.AuthenticateAsync(CubeCommunityDefaults.CookieScheme);
        await FinishFailureAsync(context, ticket.Properties, "session_expired");
    }

    private static async Task FinishFailureAsync(HttpContext context, AuthenticationProperties? properties, string code)
    {
        await context.SignOutAsync(CubeCommunityDefaults.CookieScheme);
        var error = TypedResults.Problem(code, statusCode: StatusCodes.Status401Unauthorized);
        var origins = context.RequestServices.GetRequiredService<OriginPolicy>();

        if (properties?.GetString("returnUrl") is { } returnUrl && origins.IsAllowed(returnUrl))
        {
            var eventType = properties.Items.ContainsKey("session") ? "ccLink" : "auth";

            await BuildCallbackRedirect(Failure(error), eventType, returnUrl).ExecuteAsync(context);
            return;
        }

        await error.ExecuteAsync(context);
    }

    private static RedirectHttpResult BuildCallbackRedirect(
        UnitResult<ProblemHttpResult> result, string eventType, string returnUrl)
    {
        var uriBuilder = new UriBuilder(returnUrl);
        var query = HttpUtility.ParseQueryString(uriBuilder.Query);

        query["type"] = eventType;
        query["status"] = result.IsSuccess ? "200" : result.Error.ProblemDetails.Status.ToString();
        query.Remove("error");
        query.Remove("reason");
        if (result.TryGetError(out var error))
        {
            var problem = error.ProblemDetails;

            query["error"] = problem.Extensions.TryGetValue("code", out var code) ? (string?)code : problem.Detail;
            if (problem.Extensions.TryGetValue("reason", out var reason))
                query["reason"] = (string?)reason;
        }

        uriBuilder.Query = query.ToString();
        return TypedResults.Redirect(uriBuilder.ToString());
    }
}