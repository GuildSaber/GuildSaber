using GuildSaber.Api.Features.Guilds.Members.AchievementStats;
using GuildSaber.Api.Features.Guilds.Members.ContextStats;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;

namespace GuildSaber.Api.Features.Guilds.Members;

public static class GuildMembersInstaller
{
    public static IServiceCollection AddGuildMembersFeature(this IServiceCollection services) => services
        .AddScoped<MemberService>()
        .AddScoped<MemberRemovalPipeline>()
        .AddSingleton<AchievementPoolCounts>()
        .AddScoped<MemberAchievementProgressService>()
        .AddSingleton<ContextStatRanks>()
        .AddTransient<MemberPointStatsPipeline>()
        .AddTransient<MemberAchievementStatsPipeline>()
        .AddTransient<MemberStatsPipeline>();
}