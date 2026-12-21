using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Auth;

internal sealed class OriginPolicy(IOptionsMonitor<RedirectSettings> settings, bool allowLocalHttp)
{
    public bool IsAllowed(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri is not { Scheme: "http" or "https", Host.Length: > 0, UserInfo.Length: 0 }
            || !uri.IsWellFormedOriginalString())
            return false;

        if (allowLocalHttp && uri.IsLoopback)
            return true;

        var origin = uri.GetLeftPart(UriPartial.Authority);

        return settings.CurrentValue.AllowedOriginUrls.Any(configuredOrigin =>
            Uri.TryCreate(configuredOrigin, UriKind.Absolute, out var configuredUri)
            && string.Equals(configuredUri.GetLeftPart(UriPartial.Authority), origin,
                StringComparison.OrdinalIgnoreCase));
    }
}