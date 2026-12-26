using GuildSaber.Api.Features.Guilds.Achievements.Lines;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.Guilds.Contexts.Categories;
using GuildSaber.Api.Features.Guilds.Points;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts;

namespace GuildSaber.Api.Features.Guilds;

public static class GuildsInstaller
{
    public static IServiceCollection AddGuildsFeature(this IServiceCollection services) => services
        .AddScoped<GuildService>()
        .AddScoped<ContextSyncService>()
        .AddScoped<GuildContextService>()
        .AddScoped<CategoryService>()
        .AddScoped<PointService>()
        .AddScoped<ScoreVerdictService>()
        .AddScoped<AchievementService>()
        .AddScoped<AchievementQueries>()
        .AddScoped<AchievementLineService>()
        .AddScoped<AchievementProfileService>()
        .AddSingleton<GuildStorage>()
        .AddSingleton<AchievementCoverCache>()
        .AddSingleton<AchievementStorage>()
        .AddSingleton<CategoryStorage>();
}