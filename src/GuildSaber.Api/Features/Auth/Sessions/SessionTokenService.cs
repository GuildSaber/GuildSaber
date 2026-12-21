using System.Security.Claims;
using System.Text;
using CSharpFunctionalExtensions;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GuildSaber.Api.Features.Auth.Sessions;

public sealed class SessionTokenService(
    IOptions<SessionCookieAuthSettings> settings,
    TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    private readonly TokenValidationParameters _tokenValidationParameters = new()
    {
        ValidIssuer = settings.Value.Issuer,
        ValidAudience = settings.Value.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Value.SigningKey)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ClockSkew = TimeSpan.Zero,
        AuthenticationType = SessionCookieDefaults.AuthenticationScheme
    };

    public readonly record struct SessionTokenInfo(
        string Token,
        UuidV7 Identifier,
        DateTimeOffset IssuedAt,
        DateTimeOffset ExpireAt
    );

    public SessionTokenInfo CreateToken(TimeSpan expiration)
    {
        var utcNow = timeProvider.GetUtcNow();
        var expireAt = utcNow.Add(expiration);
        var identifier = UuidV7.Create(utcNow);
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Value.Issuer,
            Audience = settings.Value.Audience,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Jti] = identifier.ToString() },
            IssuedAt = utcNow.UtcDateTime,
            Expires = expireAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(_tokenValidationParameters.IssuerSigningKey,
                SecurityAlgorithms.HmacSha256)
        });

        return new SessionTokenInfo(token, identifier, utcNow, expireAt);
    }

    public async Task<Result<ClaimsPrincipal>> ValidateTokenAsync(string token)
        => await _handler.ValidateTokenAsync(token, _tokenValidationParameters)
            is { IsValid: true, ClaimsIdentity: { } identity }
            ? new ClaimsPrincipal(identity)
            : Failure<ClaimsPrincipal>("Invalid session cookie.");
}