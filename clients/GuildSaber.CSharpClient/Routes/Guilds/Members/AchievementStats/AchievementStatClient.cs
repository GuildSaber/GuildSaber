using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CSharpFunctionalExtensions;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;

/// <summary>Client for reading a member's achievement progression.</summary>
public sealed class AchievementStatClient(
    HttpClient httpClient,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    /// <summary>Gets the member's current and next checkpoints and their visible profile items.</summary>
    public Task<Result<MemberAchievementProgress?>> GetByPlayerIdAsync(
        PlayerId playerId, ContextId contextId, CancellationToken token = default)
        => GetAsync<MemberAchievementProgress>($"contexts/{contextId}/members/{playerId}/achievement-progress", token);

    /// <summary>Gets achievement progression for the authenticated member.</summary>
    public Task<Result<MemberAchievementProgress?>> GetAtMeAsync(ContextId contextId, CancellationToken token = default)
        => GetAsync<MemberAchievementProgress>($"contexts/{contextId}/members/@me/achievement-progress", token);

    /// <summary>Gets earned checkpoints and role eligibility using Discord bot authentication.</summary>
    public Task<Result<DiscordAchievementProgress?>> GetDiscordProgressAtMeAsync(
        ContextId contextId, CancellationToken token = default)
        => GetAsync<DiscordAchievementProgress>($"contexts/{contextId}/members/@me/achievement-progress/discord",
            token);

    /// <summary>Gets progress for each checkpoint in a line in its authored order.</summary>
    public Task<Result<LineProgressDetail?>> GetLineAsync(
        ContextId contextId, PlayerId playerId, AchievementLineId lineId, CancellationToken token = default)
        => GetAsync<LineProgressDetail>($"contexts/{contextId}/members/{playerId}/achievement-progress/lines/{lineId}",
            token);

    /// <summary>Gets progress for an achievement visible to the viewer.</summary>
    public Task<Result<CheckpointProgress.Visible?>> GetAchievementAsync(
        ContextId contextId, PlayerId playerId, AchievementId achievementId, CancellationToken token = default)
        => GetAsync<CheckpointProgress.Visible>(
            $"contexts/{contextId}/members/{playerId}/achievement-progress/achievements/{achievementId}", token);

    /// <summary>Gets progress across the achievements visible to the viewer.</summary>
    public Task<Result<CheckpointProgress.Visible[]?>> GetAchievementsAsync(
        ContextId contextId, PlayerId playerId, CancellationToken token = default)
        => GetAsync<CheckpointProgress.Visible[]>(
            $"contexts/{contextId}/members/{playerId}/achievement-progress/achievements",
            token);

    private async Task<Result<T?>> GetAsync<T>(string path, CancellationToken token) where T : class
    {
        using var response = await httpClient.GetAsync(new Uri(path, UriKind.Relative), authenticationHeader, token)
            .ConfigureAwait(false);
        var content = response.Content;
        return response.StatusCode switch
        {
            HttpStatusCode.NotFound => Success<T?>(null),
            _ when response.IsSuccessStatusCode
                => await TryAsync(() => content.ReadFromJsonAsync<T>(jsonOptions, token), token).ConfigureAwait(false),
            _ => Failure<T?>(
                $"GET {path} failed: {(int)response.StatusCode} ({response.ReasonPhrase})")
        };
    }
}