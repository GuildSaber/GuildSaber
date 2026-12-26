using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.CubeCommunity;
using GuildSaber.Api.Features.Auth.CustomApiKey;
using GuildSaber.Api.Features.Auth.CustomApiKey.Interfaces;
using GuildSaber.Api.Features.Auth.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Auth;

public static class AuthInstaller
{
    public static WebApplicationBuilder AddAuthFeature(this WebApplicationBuilder builder)
    {
        var allowLocalHttp = AuthSettings.AllowsLocalHttp(builder);

        builder.Services.AddCors();
        builder.Services.AddOptions<CorsOptions>().Configure<OriginPolicy>((options, origins) => options
            .AddDefaultPolicy(policy => policy
                .SetIsOriginAllowed(origins.IsAllowed)
                .AllowAnyMethod()
                .AllowAnyHeader()
                .WithExposedHeaders("Retry-After")
                .AllowCredentials()));

        builder.Services
            .AddSingleton(provider => new OriginPolicy(provider.GetRequiredService<IOptionsMonitor<RedirectSettings>>(),
                allowLocalHttp))
            .AddSingleton<SessionTokenService>()
            .AddSingleton(new SessionCookieService(builder.Environment, allowLocalHttp))
            .AddScoped<IClaimsTransformation, GuildPermissionClaimTransformer>()
            .AddScoped<SessionValidator>()
            .AddScoped<SessionService>()
            .AddSingleton<IAuthorizationHandler, GuildPermissionHandler>()
            .AddScoped<ICustomApiKeyAuthenticationService, CustomApiKeyAuthenticationService>();

        builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = SessionCookieDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = SessionCookieDefaults.AuthenticationScheme;
            })
            .AddScheme<AuthenticationSchemeOptions, SessionCookieAuthenticationHandler>(
                SessionCookieDefaults.AuthenticationScheme, _ => { })
            .AddCubeCommunity(allowLocalHttp)
            .AddScheme<AuthenticationSchemeOptions, CustomApiKeyAuthenticationHandler>(
                BasicAuthenticationDefaults.AuthenticationScheme, _ => { });

        builder.Services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .AddAuthenticationSchemes(
                    SessionCookieDefaults.AuthenticationScheme,
                    BasicAuthenticationDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .Build())
            .AddPolicy(AuthConstants.SessionPolicy, policy => policy
                .AddAuthenticationSchemes(SessionCookieDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser())
            .AddManagerAuthorizationPolicy()
            .AddOptionalAuthenticationPolicy()
            .AddGuildAuthorizationPolicies();

        return builder;
    }
}