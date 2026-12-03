using AspNet.Security.OAuth.BeatLeader;
using AspNet.Security.OAuth.Discord;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Setup;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public class OriginPolicyTests
{
    [Test]
    [Arguments("Development", true, true)]
    [Arguments("Development", false, false)]
    [Arguments("Staging", true, false)]
    [Arguments("Production", true, false)]
    [Arguments("Production", false, false)]
    public void LocalAccess_RequiresAnExplicitDevelopmentOptIn(string environment, bool optIn, bool allowLocal)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration["AuthSettings:AllowLocalHttp"] = optIn.ToString();
        builder.Configuration["AuthSettings:Redirect:AllowedOriginUrls:0"] = "https://guildsaber.com";
        builder.Configuration["AuthSettings:Redirect:AllowedOriginUrls:1"] = "https://dev.guildsaber.com:8443/path";
        builder.Configuration["AuthSettings:Redirect:AllowedOriginUrls:2"] = "http://localhost:9000";
        builder.Configuration["AuthSettings:BeatLeader:ClientId"] = "test";
        builder.Configuration["AuthSettings:BeatLeader:ClientSecret"] = "test";
        builder.Configuration["AuthSettings:Discord:ClientId"] = "test";
        builder.Configuration["AuthSettings:Discord:ClientSecret"] = "test";
        builder.AddSettings().AddAuthFeature();

        using var services = builder.Services.BuildServiceProvider();
        var redirects = services.GetRequiredService<OriginPolicy>();
        var cors = services.GetRequiredService<IOptions<CorsOptions>>().Value;
        var policy = cors.GetPolicy(cors.DefaultPolicyName)!;

        foreach (var (url, allowed) in new[]
                 {
                     ("http://localhost", allowLocal),
                     ("https://LOCALHOST:5044/auth", allowLocal),
                     ("http://127.0.0.1:5173", allowLocal),
                     ("http://[::1]:5173", allowLocal),
                     ("https://192.168.42.123:5044/auth?from=lan", allowLocal),
                     ("https://guildsaber.com/auth", true),
                     ("https://dev.guildsaber.com:8443/auth", true),
                     ("http://localhost:9000/auth", true),
                     ("http://192.167.255.255", false),
                     ("http://192.169.0.0", false),
                     ("http://192.168.42.123.example.com", false),
                     ("ftp://192.168.42.123", false),
                     ("https://user@guildsaber.com/auth", false),
                     ("https://guildsaber.com:8443", false),
                     ("http://guildsaber.com", false),
                     ("not-a-url", false)
                 })
        {
            redirects.IsAllowed(url).Should().Be(allowed, url);
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                policy.IsOriginAllowed(uri.GetLeftPart(UriPartial.Authority)).Should().Be(allowed, url);
        }

        var response = new DefaultHttpContext { Request = { Scheme = "http" } }.Response;
        services.GetRequiredService<SessionCookieService>()
            .Append(response, "token", DateTimeOffset.UtcNow.AddHours(1));
        response.GetTypedHeaders().SetCookie.Single().Secure.Should().Be(!allowLocal);

        var cookies = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();
        var securePolicy = allowLocal ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        cookies.Get(AuthConstants.BeatLeaderCookieScheme).Cookie.SecurePolicy.Should().Be(securePolicy);
        cookies.Get(AuthConstants.DiscordCookieScheme).Cookie.SecurePolicy.Should().Be(securePolicy);

        var beatLeader = services.GetRequiredService<IOptionsMonitor<BeatLeaderAuthenticationOptions>>()
            .Get(BeatLeaderAuthenticationDefaults.AuthenticationScheme);
        var discord = services.GetRequiredService<IOptionsMonitor<DiscordAuthenticationOptions>>()
            .Get(DiscordAuthenticationDefaults.AuthenticationScheme);
        foreach (var cookie in new[] { beatLeader.CorrelationCookie, discord.CorrelationCookie })
        {
            cookie.SecurePolicy.Should().Be(securePolicy);
            cookie.SameSite.Should().Be(allowLocal ? SameSiteMode.Lax : SameSiteMode.None);
        }
    }
}