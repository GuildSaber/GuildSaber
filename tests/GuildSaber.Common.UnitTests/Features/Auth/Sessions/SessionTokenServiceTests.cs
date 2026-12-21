using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GuildSaber.Common.UnitTests.Features.Auth.Sessions;

public class SessionTokenServiceTests
{
    private const string Issuer = "GuildSaber";
    private const string Audience = "GuildSaber.Website";
    private static readonly string _key = new('s', 64);

    private readonly SessionTokenService _tokens = new(Options.Create(new SessionCookieAuthSettings
    {
        Issuer = Issuer,
        Audience = Audience,
        SigningKey = _key
    }), TimeProvider.System);

    [Test]
    public async Task ValidateToken_ShouldAcceptAnExistingSessionAndKeepItsIdentifier()
    {
        var id = UuidV7.Create();
        var result = await _tokens.ValidateTokenAsync(CreateCookie(id));

        result.Value.GetSessionId().Should().Be(id);
        result.Value.Identity!.AuthenticationType.Should().Be(SessionCookieDefaults.AuthenticationScheme);
    }

    [Test]
    public async Task ValidateToken_ShouldRejectInvalidCookies()
    {
        var id = UuidV7.Create();

        (await _tokens.ValidateTokenAsync("malformed")).IsFailure.Should().BeTrue();
        (await _tokens.ValidateTokenAsync(CreateCookie(id, issuer: "Other"))).IsFailure.Should().BeTrue();
        (await _tokens.ValidateTokenAsync(CreateCookie(id, audience: "Other"))).IsFailure.Should().BeTrue();
        (await _tokens.ValidateTokenAsync(CreateCookie(id, key: new string('x', 64)))).IsFailure.Should().BeTrue();
        (await _tokens.ValidateTokenAsync(CreateCookie(id, algorithm: SecurityAlgorithms.HmacSha512)))
            .IsFailure.Should().BeTrue();
        (await _tokens.ValidateTokenAsync(CreateCookie(id, expiresInMinutes: -1))).IsFailure.Should().BeTrue();
    }

    private static string CreateCookie(
        UuidV7 id, string issuer = Issuer, string audience = Audience, string? key = null,
        string algorithm = SecurityAlgorithms.HmacSha256, int expiresInMinutes = 5)
        => new JwtSecurityTokenHandler().CreateEncodedJwt(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Jti, id.ToString())]),
            IssuedAt = DateTime.UtcNow.AddMinutes(-2),
            NotBefore = DateTime.UtcNow.AddMinutes(-2),
            Expires = DateTime.UtcNow.AddMinutes(expiresInMinutes),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? _key)),
                algorithm)
        });
}