using GuildSaber.Api;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Features.Guilds;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Features.LegacyGS;
using GuildSaber.Api.Features.MapRequests;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.Scores;
using GuildSaber.Api.Features.Songs;
using GuildSaber.Api.Features.Website;
using GuildSaber.Api.Setup;
using MyCSharp.HttpUserAgentParser.AspNetCore.DependencyInjection;
using MyCSharp.HttpUserAgentParser.DependencyInjection;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services
    .AddHybridCache();

builder
    .AddSettings()
    .AddTrustedProxies()
    .AddRequestLimits()
    .AddAuthFeature()
    .AddDatabase()
    .AddExternalApis()
    .AddBackgroundQueues()
    .AddApiDefaults();

builder.Services
    .AddHttpContextAccessor()
    .AddHttpUserAgentParser()
    .AddHttpUserAgentParserAccessor();

builder.Services
    .AddPlayersFeature()
    .AddScoresFeature()
    .AddSongsFeature()
    .AddGuildsFeature()
    .AddGuildMembersFeature()
    .AddLegacyGuildSaberFeature()
    .AddRankedMapsFeature()
    .AddMapRequestsFeature()
    .AddPointCurvesFeature()
    .AddWebsiteFeature();

var app = builder.Build();

app.UseExceptionHandler()
    .UseStatusCodePages();

app.UseForwardedHeaders()
    .UseCors()
    .UseClientRateLimits()
    .UseAuthentication()
    .UseMiddleware<SessionCookieRequestVerificationMiddleware>()
    .UseAuthorization()
    .UseRateLimiter()
    .UseOutputCache();

app.UseWebsiteFeature()
    .UseFileServer("/website");

app.MapOpenApi().CacheOutput();
app.MapDefaultEndpoints()
    .MapEndpoints<IApiMarker>();

app.MapScalarApiReference("/docs", options => options
    .WithTitle("GuildSaber's Api")
    .WithTheme(ScalarTheme.Purple)
    .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch)
    .AddPreferredSecuritySchemes(
        SessionCookieDefaults.AuthenticationScheme,
        SessionCookieDefaults.RequestVerificationHeaderName)
    .AddApiKeyAuthentication(SessionCookieDefaults.RequestVerificationHeaderName, x =>
    {
        x.Name = SessionCookieDefaults.RequestVerificationHeaderName;
        x.Value = SessionCookieDefaults.RequestVerificationHeaderValue;
    })
    .EnablePersistentAuthentication());

app.MapGet("/", () => Results.Redirect("/docs")).ExcludeFromDescription();

app.MapFallbackToFile("/website/{*path:nonfile}", "website/index.html", new StaticFileOptions
{
    RequestPath = "/website"
});

app.Run();