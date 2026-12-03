using System;
using GuildSaber.Mod.Helpers;

namespace GuildSaber.Mod.Features.GuildSaber;

internal sealed record GuildSaberServer
{
    private static readonly GuildSaberServer _prod = new(ApiEnv.Prod, Constants.ProdApiBaseUrl);
    private static readonly GuildSaberServer _dev = new(ApiEnv.Dev, Constants.DevApiBaseUrl);
    private static readonly GuildSaberServer _local = new(ApiEnv.Local, Constants.LocalApiBaseUrl);

    private GuildSaberServer(ApiEnv environment, Uri apiUri) => (Environment, ApiUri) = (environment, apiUri);

    public ApiEnv Environment { get; }
    public Uri ApiUri { get; }
    public string? CustomApiUrl => Environment == ApiEnv.Custom ? ApiUri.AbsoluteUri : null;

    public Uri WebsiteUri => Environment switch
    {
        ApiEnv.Custom when ApiUri.AbsolutePath.EndsWith("/api/", StringComparison.Ordinal) => new Uri(ApiUri, "../"),
        ApiEnv.Custom when ApiUri.Port == Constants.LocalApiBaseUrl.Port && ApiUri.AbsolutePath == "/"
            => new UriBuilder(ApiUri) { Port = Constants.LocalWebsiteBaseUrl.Port }.Uri,
        ApiEnv.Custom => new Uri(ApiUri, "website/"),
        _ => Environment.ToWebsiteUri()
    };

    public static GuildSaberServer? Preset(ApiEnv environment) => environment switch
    {
        ApiEnv.Prod => _prod,
        ApiEnv.Dev => _dev,
        ApiEnv.Local => _local,
        _ => null
    };

    public static GuildSaberServer? ParseCustom(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        value = value.Trim();
        if (!value.Contains("://")) value = "http://" + value;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
               && uri.Scheme is "http" or "https" && uri.Host.Length > 0
               && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            ? new GuildSaberServer(ApiEnv.Custom, new Uri(uri.AbsoluteUri.TrimEnd('/') + "/"))
            : null;
    }

    public bool Matches(ApiEnv environment, string? customApiUrl)
        => environment == Environment
           && (environment != ApiEnv.Custom
               || customApiUrl == CustomApiUrl
               || ParseCustom(customApiUrl) == this);
}