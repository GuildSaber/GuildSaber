using GuildSaber.Api.Features.Guilds.Achievements.Lines;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Contexts.Categories;

namespace GuildSaber.Api.Features.Guilds;

public static class GuildsInstaller
{
    public static IServiceCollection AddGuildsFeature(this IServiceCollection services) => services
        .AddScoped<GuildService>()
        .AddScoped<AchievementService>()
        .AddScoped<AchievementQueries>()
        .AddScoped<AchievementLineService>()
        .AddScoped<AchievementProfileService>()
        .AddSingleton<GuildStorage>()
        .AddSingleton<AchievementStorage>()
        .AddSingleton<CategoryStorage>();
}