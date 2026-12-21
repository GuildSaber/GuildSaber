using System.Text.Encodings.Web;
using GuildSaber.Api.Features.Auth.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Auth.Sessions;

internal delegate Task SessionChallenge(HttpContext context);

public sealed class SessionCookieAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionCookieService cookieService,
    SessionTokenService tokenService,
    SessionValidator sessionValidator)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(cookieService.CookieName, out var token) ||
            string.IsNullOrWhiteSpace(token))
            return AuthenticateResult.NoResult();

        if (!(await tokenService.ValidateTokenAsync(token)).TryGetValue(out var principal, out var error))
            return AuthenticateResult.Fail(error);
        if (principal.GetSessionId() is not { } sessionId)
            return AuthenticateResult.Fail("Session ID not found in session cookie.");

        var validation = await sessionValidator.ValidateAndApplySessionAsync(sessionId, principal);

        return validation.TryGetError(out var sessionError)
            ? AuthenticateResult.Fail(sessionError)
            : AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Context.GetEndpoint()?.Metadata.GetMetadata<SessionChallenge>() is { } challenge)
            return challenge(Context);

        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }
}