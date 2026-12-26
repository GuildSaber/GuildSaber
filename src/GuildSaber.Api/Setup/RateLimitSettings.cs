using System.ComponentModel.DataAnnotations;

namespace GuildSaber.Api.Setup;

public sealed class RateLimitSettings
{
    public const string SectionKey = "RateLimits";

    [Range(1, int.MaxValue)] public int MaxConcurrentRequests { get; init; } = 128;
    [Range(1, int.MaxValue)] public int MaxConcurrentRequestsPerClient { get; init; } = 48;
    [Range(1, int.MaxValue)] public int MaxConcurrentPlayerReads { get; init; } = 96;
    [Range(0, int.MaxValue)] public int MaxQueuedPlayerReads { get; init; } = 10_000;
    [Range(1, int.MaxValue)] public int MaxConcurrentPlaylistReads { get; init; } = 16;
    [Range(0, int.MaxValue)] public int MaxQueuedPlaylistReads { get; init; } = 128;
    [Range(1, int.MaxValue)] public int RequestBurst { get; init; } = 180;
    [Range(1, int.MaxValue)] public int RequestsPerSecond { get; init; } = 20;
    [Range(1, int.MaxValue)] public int SignInBurst { get; init; } = 30;
    [Range(1, int.MaxValue)] public int SignInsPerSecond { get; init; } = 2;
    [Range(1, int.MaxValue)] public int WriteBurst { get; init; } = 60;
    [Range(1, int.MaxValue)] public int WritesPerSecond { get; init; } = 10;
    [Range(1, int.MaxValue)] public int ExpensiveBurst { get; init; } = 15;
    [Range(1, int.MaxValue)] public int ExpensivePerSecond { get; init; } = 1;
}