using System.Reflection;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Guilds;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.MapRequests.Settings;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Common.Settings;

namespace GuildSaber.Api.Setup;

public static class SettingsSetup
{
    public static WebApplicationBuilder AddSettings(this WebApplicationBuilder builder)
    {
        var authSettings = builder.Configuration.GetSection(AuthSettings.AuthSettingsSectionKey);
        builder.Services
            .AddOptionsWithValidateOnStart<AuthSettings>()
            .Bind(authSettings).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<ManagerSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.Manager))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<SessionSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.Session))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<SessionCookieAuthSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.SessionCookie))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<BeatLeaderAuthSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.BeatLeader))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<DiscordAuthSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.Discord))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<ApiKeyAuthSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.ApiKey))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<RedirectSettings>()
            .Bind(authSettings.GetSection(nameof(AuthSettings.Redirect))).ValidateDataAnnotations();

        var guildSettings = builder.Configuration.GetSection(GuildSettings.GuildSettingsSectionKey);
        builder.Services
            .AddOptionsWithValidateOnStart<GuildSettings>()
            .Bind(guildSettings).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<GuildCreationSettings>()
            .Bind(guildSettings.GetSection(nameof(GuildSettings.Creation))).ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<GuildContextSettings>()
            .Bind(guildSettings.GetSection(nameof(GuildSettings.Contexts))).ValidateDataAnnotations();

        var s3Options = builder.Services.AddOptions<S3Settings>()
            .Bind(builder.Configuration.GetSection(S3Settings.SectionKey)).ValidateDataAnnotations()
            .Validate(x => x.Endpoint is { IsAbsoluteUri: true, Scheme: "https" },
                "S3 requires an absolute HTTPS endpoint.");

        // The OpenAPI build starts a mock host without the deployment's storage settings.
        if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
            s3Options.ValidateOnStart();

        builder.Services
            .AddOptionsWithValidateOnStart<RankedMapSettings>()
            .Bind(builder.Configuration.GetSection(RankedMapSettings.RankedMapSettingsSectionKey))
            .ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<MapRequestBoostSettings>()
            .Bind(builder.Configuration.GetSection(MapRequestBoostSettings.SectionKey))
            .ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<MapProposalReviewSettings>()
            .Bind(builder.Configuration.GetSection(MapProposalReviewSettings.SectionKey))
            .ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<MapRequestSettings>()
            .Bind(builder.Configuration.GetSection(MapRequestSettings.SectionKey))
            .ValidateDataAnnotations();
        builder.Services
            .AddOptionsWithValidateOnStart<LinkSettings>()
            .Bind(builder.Configuration.GetSection(LinkSettings.LinkSettingsSectionsKey))
            .ValidateDataAnnotations();

        return builder;
    }
}