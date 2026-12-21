using System.ComponentModel.DataAnnotations;

namespace GuildSaber.Api.Features.Auth;

public class AuthSettings
{
    public const string AuthSettingsSectionKey = "AuthSettings";

    public bool AllowLocalHttp { get; init; }

    [Required] public required SessionSettings Session { get; init; }
    [Required] public required SessionCookieAuthSettings SessionCookie { get; init; }
    [Required] public required CubeCommunityAuthSettings CubeCommunity { get; init; }
    [Required] public required RedirectSettings Redirect { get; init; }
    [Required] public required ManagerSettings Manager { get; init; }
    [Required] public required ApiKeyAuthSettings ApiKey { get; init; }

    internal static bool AllowsLocalHttp(WebApplicationBuilder builder)
        => builder.Environment.IsDevelopment()
           && builder.Configuration.GetValue<bool>($"{AuthSettingsSectionKey}:{nameof(AllowLocalHttp)}");
}

public class ManagerSettings
{
    [Required] public required string[] SteamIds { get; init; }
}

public class RedirectSettings
{
    public string[] AllowedOriginUrls { get; init; } = [];
}

public class SessionSettings
{
    [Required] public required TimeSpan ExpireAfter { get; init; }
    [Required] public required int MaxSessionCount { get; init; }
}

public class SessionCookieAuthSettings
{
    [Required] public required string Issuer { get; init; }
    [Required] public required string Audience { get; init; }
    [Required, MinLength(32)] public required string SigningKey { get; init; }
}

public class CubeCommunityAuthSettings
{
    [Required] public required string ClientId { get; init; }
    public string? ClientSecret { get; init; }
    public bool AllowRegistration { get; init; } = true;
}

public class ApiKeyAuthSettings
{
    [Required] public required string Key { get; init; }
}