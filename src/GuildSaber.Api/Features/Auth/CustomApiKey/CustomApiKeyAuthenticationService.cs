using System.Security.Claims;
using GuildSaber.Api.Features.Auth.CustomApiKey.Interfaces;
using GuildSaber.Api.Features.Auth.CustomApiKey.ValidationTypes;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Auth.CustomApiKey;

public class CustomApiKeyAuthenticationService(
    IOptions<ApiKeyAuthSettings> settings,
    ServerDbContext dbContext) : ICustomApiKeyAuthenticationService
{
    public async Task<AuthenticateResult> AuthenticateAsync(BasicCredential credential, CancellationToken token)
    {
        if (!settings.Value.Key.Equals(credential.Password, StringComparison.Ordinal))
            return AuthenticateResult.Fail("Invalid API key.");

        if (!DiscordId.TryParse(credential.User).TryGetValue(out var discordId))
            return AuthenticateResult.Fail("Invalid Discord ID format.");

        var playerId = await dbContext.Players
            .Where(x => x.LinkedAccounts.DiscordId == discordId)
            .Select(x => (PlayerId?)x.Id)
            .FirstOrDefaultAsync(token);
        if (playerId is null)
            return AuthenticateResult.Fail("No player associated with the provided Discord ID.");

        var identity = new ClaimsIdentity(
            [new Claim(AuthConstants.PlayerIdClaimType, playerId.Value.ToString())],
            BasicAuthenticationDefaults.AuthenticationScheme
        );

        return AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), BasicAuthenticationDefaults.AuthenticationScheme)
        );
    }
}