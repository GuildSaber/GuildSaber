using GuildSaber.Api.Features.RankedMaps.Pipelines;

namespace GuildSaber.Api.Features.RankedMaps;

public static class RankedMapsInstaller
{
    public static IServiceCollection AddRankedMapsFeature(this IServiceCollection services) => services
        .AddScoped<RankedMapLimitService>()
        .AddScoped<RankedMapQueries>()
        .AddTransient<AddRankedMapPipeline>()
        .AddTransient<EditRankedMapPipeline>()
        .AddTransient<CopyContextRankingsPipeline>()
        .AddTransient<ApplyMapProposalPipeline>();
}