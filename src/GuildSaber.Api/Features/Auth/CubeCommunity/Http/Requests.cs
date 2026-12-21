namespace GuildSaber.Api.Features.Auth.CubeCommunity.Http;

public static class CubeCommunityRequests
{
    /// <param name="ReturnUrl">
    /// Absolute URL on an allowed website origin. The callback redirects there with type (auth or ccLink),
    /// status and an error code on failure. Omit to receive 204 or Problem Details directly.
    /// </param>
    public readonly record struct ChallengeOptions([property: FromQuery(Name = "returnUrl")] string? ReturnUrl = null);
}