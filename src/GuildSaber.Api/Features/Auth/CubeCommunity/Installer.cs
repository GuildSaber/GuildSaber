using System.Security.Claims;
using System.Text.Json;
using GuildSaber.Api.Features.Auth.CubeCommunity.Http;
using GuildSaber.Common.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GuildSaber.Api.Features.Auth.CubeCommunity;

internal static class CubeCommunityInstaller
{
    public static AuthenticationBuilder AddCubeCommunity(this AuthenticationBuilder builder, bool allowLocalHttp)
    {
        // The OIDC handler logs provider error descriptions before OnRemoteFailure can sanitize them.
        builder.Services.AddLogging(logging => logging.AddFilter(typeof(OpenIdConnectHandler).FullName, LogLevel.None));
        builder.Services.AddScoped<CubeCommunitySignInService>();
        builder.Services.AddOptions<OpenIdConnectOptions>(CubeCommunityDefaults.AuthenticationScheme)
            .Configure<IOptions<CubeCommunityAuthSettings>>((options, settings) =>
            {
                options.ClientId = settings.Value.ClientId;
                options.ClientSecret = settings.Value.ClientSecret;
            });

        return builder
            .AddOpenIdConnect(CubeCommunityDefaults.AuthenticationScheme, options =>
            {
                options.Authority = CubeCommunityDefaults.Issuer;
                options.SignInScheme = CubeCommunityDefaults.CookieScheme;
                options.CallbackPath = CubeCommunityDefaults.CallbackPath;
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.ResponseMode = OpenIdConnectResponseMode.Query;
                options.UsePkce = true;
                options.MapInboundClaims = false;
                options.SaveTokens = false;
                options.Scope.Add("accounts");
                options.Scope.Add("discord");
                options.TokenValidationParameters.ValidIssuer = CubeCommunityDefaults.Issuer;
                options.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];

                if (allowLocalHttp)
                {
                    options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                    options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                    options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                    options.NonceCookie.SameSite = SameSiteMode.Lax;
                }

                options.Events.OnRedirectToIdentityProvider = context =>
                {
                    context.ProtocolMessage.RedirectUri = allowLocalHttp
                        ? "http://localhost:5042/signin-cc"
                        : new Uri(context.HttpContext.RequestServices.GetRequiredService<IOptions<LinkSettings>>()
                            .Value.ApiBaseUri, options.CallbackPath.Value!).AbsoluteUri;
                    if (context.Properties.Items.ContainsKey("session"))
                        context.ProtocolMessage.Prompt = "login";
                    return Task.CompletedTask;
                };
                options.Events.OnTokenValidated = context =>
                {
                    // Callback order and ticket expiry must both use CC's signed issue time.
                    context.Properties!.IssuedUtc = context.SecurityToken.IssuedAt;

                    // JWT claims lose empty arrays. An empty list and a missing scope need different errors.
                    if (context.SecurityToken.Payload.TryGetValue("linked_accounts", out var accounts)
                        && context.Principal?.Identity is ClaimsIdentity identity)
                    {
                        foreach (var claim in identity.FindAll("linked_accounts").ToArray())
                            identity.RemoveClaim(claim);
                        identity.AddClaim(new Claim("linked_accounts", JsonSerializer.Serialize(accounts)));
                    }

                    return Task.CompletedTask;
                };
                options.Events.OnRemoteFailure = CubeCommunityEndpoints.HandleRemoteFailureAsync;
            })
            .AddCookie(CubeCommunityDefaults.CookieScheme, options =>
            {
                options.Cookie.Name = allowLocalHttp ? "GuildSaber.CubeCommunity" : "__Host-GuildSaber.CubeCommunity";
                options.Cookie.Path = "/";
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy =
                    allowLocalHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
                options.SlidingExpiration = false;
            });
    }
}