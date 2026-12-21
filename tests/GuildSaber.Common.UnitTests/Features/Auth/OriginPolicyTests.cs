using AwesomeAssertions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.CubeCommunity;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Setup;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public class OriginPolicyTests
{
    [Test]
    public void SignIn_ShouldSuppressRawProviderLogsWithoutSilencingApplicationErrors()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        builder.Logging.AddConsole();
        builder.AddAuthFeature();

        using var services = builder.Services.BuildServiceProvider();

        services.GetRequiredService<ILogger<OpenIdConnectHandler>>().IsEnabled(LogLevel.Error).Should().BeFalse();
        services.GetRequiredService<ILogger<CubeCommunitySignInService>>().IsEnabled(LogLevel.Error).Should().BeTrue();
    }

    [Test]
    [Arguments(CubeCommunityDefaults.LocalClientId, null)]
    [Arguments(CubeCommunityDefaults.LocalClientId, "secret")]
    [Arguments("hosted", null)]
    public void HostedSignIn_ShouldRejectInvalidClientSettings(string clientId, string? secret)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        builder.Configuration["AuthSettings:AllowLocalHttp"] = "true";
        builder.Configuration["AuthSettings:CubeCommunity:ClientId"] = clientId;
        builder.Configuration["AuthSettings:CubeCommunity:ClientSecret"] = secret;
        builder.AddSettings().AddAuthFeature();

        using var services = builder.Services.BuildServiceProvider();
        var options = services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>();
        var configure = () => options.Get(CubeCommunityDefaults.AuthenticationScheme);

        configure.Should().Throw<OptionsValidationException>();
    }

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
        builder.Configuration["AuthSettings:CubeCommunity:ClientId"] =
            allowLocal ? CubeCommunityDefaults.LocalClientId : "test";
        builder.Configuration["AuthSettings:CubeCommunity:ClientSecret"] = allowLocal ? null : "test";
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
                     ("https://192.168.42.123:5044/auth?from=lan", false),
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
        var ticket = cookies.Get(CubeCommunityDefaults.CookieScheme).Cookie;

        ticket.SecurePolicy.Should().Be(securePolicy);
        ticket.Name.Should().Be(allowLocal ? "GuildSaber.CubeCommunity" : "__Host-GuildSaber.CubeCommunity");
        ticket.Path.Should().Be("/");
        ticket.Domain.Should().BeNull();
        ticket.HttpOnly.Should().BeTrue();

        var options = services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(CubeCommunityDefaults.AuthenticationScheme);

        options.ClientId.Should().Be(allowLocal ? CubeCommunityDefaults.LocalClientId : "test");
        options.ClientSecret.Should().Be(allowLocal ? null : "test");
        options.Scope.Should().BeEquivalentTo("openid", "profile", "accounts", "discord");
        options.UsePkce.Should().BeTrue();
        options.SaveTokens.Should().BeFalse();
        options.ResponseMode.Should().Be("query");
        options.ResponseType.Should().Be("code");
        foreach (var cookie in new[] { options.CorrelationCookie, options.NonceCookie })
        {
            cookie.SecurePolicy.Should().Be(securePolicy);
            cookie.SameSite.Should().Be(allowLocal ? SameSiteMode.Lax : SameSiteMode.None);
        }
    }
}