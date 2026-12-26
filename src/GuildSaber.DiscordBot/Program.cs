using System.Net.Http.Headers;
using GuildSaber.Common.Settings;
using GuildSaber.Database;
using GuildSaber.Database.Contexts.DiscordBot;
using GuildSaber.DiscordBot.Core.Host;
using GuildSaber.DiscordBot.Settings;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
    .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Services
    .AddOptionsWithValidateOnStart<AuthSettings>()
    .Bind(builder.Configuration.GetSection(AuthSettings.AuthSettingsSectionKey)).ValidateDataAnnotations();
builder.Services
    .AddOptionsWithValidateOnStart<EmojiSettings>()
    .Bind(builder.Configuration.GetSection(EmojiSettings.EmojiSettingsSectionKey)).ValidateDataAnnotations();
builder.Services
    .AddOptionsWithValidateOnStart<LinkSettings>()
    .Bind(builder.Configuration.GetSection(LinkSettings.LinkSettingsSectionsKey)).ValidateDataAnnotations();

builder.AddNpgsqlDbContext<DiscordBotDbContext>(connectionName: Constants.DiscordBotDbConnectionStringKey,
    configureDbContextOptions: options => options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

builder.Services.AddHttpClient("GuildSaber", client =>
    {
        client.BaseAddress = new Uri("https+http://api");
        client.DefaultRequestHeaders.Add("User-Agent", "GuildSaber-Bot");
        // A refresh after a command repopulates the bot's own long-lived guild cache.
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };
    }).UseSocketsHttpHandler((handler, _) => handler.PooledConnectionLifetime = TimeSpan.FromMinutes(5))
    .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

builder.AddServiceDefaults();

builder.Services.AddHybridCache();
builder.Services.AddDiscordBot(builder.Configuration);

var app = builder.Build();

app.Run();