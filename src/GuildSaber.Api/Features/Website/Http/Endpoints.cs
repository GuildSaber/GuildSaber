using GuildSaber.Api.Extensions;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GuildSaber.Api.Features.Website.Http;

public sealed class WebsiteEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints) => endpoints.MapGet("/website/encore", OpenEncore)
        .WithName("OpenEncore")
        .ExcludeFromDescription();

    private static RedirectHttpResult OpenEncore()
        => TypedResults.Redirect(
            "encore://add-source?url=https://raw.githubusercontent.com/GuildSaber/GuildSaber/dev/encore/index.json");
}
