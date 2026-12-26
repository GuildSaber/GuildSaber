namespace GuildSaber.Api.Extensions;

public static class OutputCacheExtensions
{
    // Opt in only on public reads whose result is independent of the viewer.
    public static RouteHandlerBuilder CachePublicRead(this RouteHandlerBuilder route)
        => route.CacheOutput(policy => policy
            .With(context => CanShare(context.HttpContext.Request))
            .SetVaryByHeader("Origin")
            .Expire(TimeSpan.FromSeconds(3)));

    private static bool CanShare(HttpRequest request)
    {
        var headers = request.Headers;

        if (headers.Cookie.Count != 0 || headers.Authorization.Count != 0 || headers.CacheControl.Count != 0)
            return false;
        if (request.QueryString.Value is { Length: > 256 }) return false;

        // Keep the full query in the key, but skip searches, deep pages and ambiguous repeated parameters.
        var query = request.Query;

        return query["page"] is [] or ["1"]
               && query["search"] is [] or [""]
               && query.All(pair => pair.Value.Count == 1);
    }
}