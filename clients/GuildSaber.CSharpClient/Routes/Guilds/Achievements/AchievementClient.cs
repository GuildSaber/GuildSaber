using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;
using GuildSaber.CSharpClient.Models;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http.AchievementProfileResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds.Achievements;

/// <summary>
/// Client for interacting with achievement endpoints.
/// </summary>
public sealed class AchievementClient(
    HttpClient httpClient,
    Uri cdnBaseUri,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    /// <summary>
    /// Gets an achievement by its ID.
    /// </summary>
    /// <param name="achievementId">The ID of the achievement to retrieve.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the achievement if found, or null if not found.</returns>
    public Task<Result<AchievementView?>> GetViewAsync(
        AchievementId achievementId, CancellationToken cancellationToken = default)
        => GetAsync<AchievementView>($"achievements/{achievementId}", cancellationToken);

    /// <summary>
    /// Gets the achievements visible to the viewer in a context.
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The visible achievements, or null if the context does not exist.</returns>
    public Task<Result<AchievementView[]?>> GetByContextIdAsync(
        ContextId contextId, CancellationToken cancellationToken = default)
        => GetAsync<AchievementView[]>($"contexts/{contextId}/achievements", cancellationToken);

    /// <summary>Gets the complete achievement definition with authoring permission.</summary>
    public Task<Result<AchievementEdit?>> GetForEditAsync(
        ContextId contextId, AchievementId achievementId, CancellationToken token = default)
        => GetAsync<AchievementEdit>($"contexts/{contextId}/achievements/{achievementId}/definition", token);

    private Task<Result<T?>> GetAsync<T>(string path, CancellationToken token) where T : class
        => SendAsync<T>(HttpMethod.Get, path, null, token: token);

    /// <summary>Gets the context's achievement lines and selected main line.</summary>
    public Task<Result<LineCatalog?>> GetLinesAsync(ContextId contextId, CancellationToken token = default)
        => GetAsync<LineCatalog>($"contexts/{contextId}/achievement-lines", token);

    /// <summary>Gets the context's achievement lines with their ordered public checkpoint IDs.</summary>
    public Task<Result<LineCatalog?>> GetLinesWithCheckpointsAsync(ContextId contextId,
                                                                   CancellationToken token = default)
        => GetAsync<LineCatalog>($"contexts/{contextId}/achievement-lines?includeCheckpoints=true", token);

    /// <summary>Gets a line with its viewer-visible checkpoint details.</summary>
    public Task<Result<Line?>> GetLineAsync(ContextId contextId, AchievementLineId lineId,
                                            CancellationToken token = default)
        => GetAsync<Line>($"contexts/{contextId}/achievement-lines/{lineId}", token);

    /// <summary>Gets a line's complete checkpoint order for editing.</summary>
    public Task<Result<LineDefinition?>> GetLineDefinitionAsync(
        ContextId contextId, AchievementLineId lineId, CancellationToken token = default)
        => GetAsync<LineDefinition>($"contexts/{contextId}/achievement-lines/{lineId}/definition", token);

    /// <summary>Creates a line with the supplied checkpoint order.</summary>
    public Task<Result<LineDefinition?>> CreateLineAsync(
        ContextId contextId, AchievementLineRequests.Definition request, CancellationToken token = default)
        => SendAsync<LineDefinition>(HttpMethod.Post, $"contexts/{contextId}/achievement-lines", request, token: token);

    /// <summary>Replaces the line's name and checkpoint order.</summary>
    public Task<Result<LineDefinition?>> UpdateLineAsync(
        ContextId contextId, AchievementLineId lineId, AchievementLineRequests.Definition request,
        CancellationToken token = default)
        => SendAsync<LineDefinition>(HttpMethod.Put, $"contexts/{contextId}/achievement-lines/{lineId}", request,
            token: token);

    /// <summary>Deletes a line or returns the references that block deletion.</summary>
    public Task<Result<bool, AchievementDeletionError>> DeleteLineAsync(
        ContextId contextId, AchievementLineId lineId, CancellationToken token = default)
        => DeleteResourceAsync($"contexts/{contextId}/achievement-lines/{lineId}", $"achievement line {lineId}", token);

    /// <summary>Replaces the line cover with a square PNG up to 2 MiB and 1024 pixels per side.</summary>
    /// <param name="contextId">Context containing the line.</param>
    /// <param name="lineId">Achievement line to update.</param>
    /// <param name="png">The PNG image stream. The request disposes the stream after sending it.</param>
    /// <param name="token">Cancellation token.</param>
    public Task<Result> UploadLineCoverAsync(
        ContextId contextId, AchievementLineId lineId, Stream png, CancellationToken token = default)
        => httpClient.UploadImageAsync($"contexts/{contextId}/achievement-lines/{lineId}/cover", png, "cover.png",
            "image/png", authenticationHeader, jsonOptions, "achievement line cover",
            $"Achievement line {lineId} not found in context {contextId}.", token);

    public Uri GetLineCoverUrl(AchievementLineId lineId) => new(cdnBaseUri, $"achievement-lines/{lineId}/cover.png");

    /// <summary>Gets the complete editor configuration for a context.</summary>
    public Task<Result<AchievementProfileResponses.Configuration?>> GetConfigurationAsync(
        ContextId contextId, CancellationToken token = default)
        => GetAsync<AchievementProfileResponses.Configuration>($"contexts/{contextId}/achievement-configuration",
            token);

    /// <summary>Gets the context's main line and default profile items.</summary>
    public Task<Result<AchievementProfileRequests.Defaults?>> GetProfileDefaultsAsync(
        ContextId contextId, CancellationToken token = default)
        => GetAsync<AchievementProfileRequests.Defaults>($"contexts/{contextId}/achievement-profile", token);

    /// <summary>Replaces the context's main line and default profile items.</summary>
    public Task<Result<AchievementProfileRequests.Defaults?>> UpdateProfileDefaultsAsync(
        ContextId contextId, AchievementProfileRequests.Defaults request, CancellationToken token = default)
        => SendAsync<AchievementProfileRequests.Defaults>(HttpMethod.Put, $"contexts/{contextId}/achievement-profile",
            request, token: token);

    /// <summary>Changes the observed main line. A competing selection returns a conflict.</summary>
    public Task<Result<MainLine?>> ChangeMainLineAsync(
        ContextId contextId, AchievementProfileRequests.ChangeMainLine request, CancellationToken token = default)
        => SendAsync<MainLine>(HttpMethod.Put, $"contexts/{contextId}/achievement-profile/main-line", request,
            token: token);

    /// <summary>Replaces only the ordered default items displayed on member profiles.</summary>
    public Task<Result<AchievementProfileRequests.Selection?>> UpdateDefaultProfileItemsAsync(
        ContextId contextId, AchievementProfileRequests.Selection request, CancellationToken token = default)
        => SendAsync<AchievementProfileRequests.Selection>(HttpMethod.Put,
            $"contexts/{contextId}/achievement-profile/items", request, token: token);

    /// <summary>Gets the authenticated member's effective profile.</summary>
    public Task<Result<MemberProfile?>> GetProfileAtMeAsync(ContextId contextId, CancellationToken token = default)
        => GetAsync<MemberProfile>($"contexts/{contextId}/members/@me/achievement-profile", token);

    /// <summary>Replaces the authenticated member's personal profile. An empty selection hides all optional items.</summary>
    public async Task<Result> UpdateProfileAtMeAsync(
        ContextId contextId, AchievementProfileRequests.Selection request, CancellationToken token = default)
        => await SendAsync<MemberProfile>(HttpMethod.Put, $"contexts/{contextId}/members/@me/achievement-profile",
            request, requireMembership: true, token: token).ConfigureAwait(false);

    /// <summary>Restores the context defaults for the authenticated member.</summary>
    public async Task<Result> ResetProfileAtMeAsync(ContextId contextId, CancellationToken token = default)
        => await SendAsync<MemberProfile>(HttpMethod.Delete, $"contexts/{contextId}/members/@me/achievement-profile",
            null, requireMembership: true, token: token).ConfigureAwait(false);

    /// <summary>Creates an achievement and queues a member-stat refresh.</summary>
    /// <param name="contextId">Context in which to create the achievement.</param>
    /// <param name="request">Complete achievement fields and completion rule.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The created achievement, or null if the context no longer exists.</returns>
    public Task<Result<AchievementEdit?>> CreateAsync(
        ContextId contextId, AchievementRequests.SaveAchievement request, CancellationToken token = default)
        => SendAsync<AchievementEdit>(HttpMethod.Post, $"contexts/{contextId}/achievements", request, token: token);

    /// <summary>Updates an achievement. Rule and progression changes queue a member-stat refresh.</summary>
    /// <param name="contextId">Context containing the achievement.</param>
    /// <param name="achievementId">Achievement to update.</param>
    /// <param name="request">Updated fields and completion rule.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The updated achievement, or null if it no longer exists in the context.</returns>
    public Task<Result<AchievementEdit?>> UpdateAsync(
        ContextId contextId, AchievementId achievementId, AchievementRequests.SaveAchievement request,
        CancellationToken token = default)
        => SendAsync<AchievementEdit>(HttpMethod.Put, $"contexts/{contextId}/achievements/{achievementId}",
            request, token: token);

    /// <summary>Deletes an achievement and queues a refresh of the remaining level progression.</summary>
    /// <param name="contextId">Context containing the achievement.</param>
    /// <param name="achievementId">Achievement to delete.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>True if the achievement was deleted, or false if it no longer exists in the context.</returns>
    public async Task<Result<bool>> DeleteAsync(
        ContextId contextId, AchievementId achievementId, CancellationToken token = default)
        => (await DeleteWithConflictAsync(contextId, achievementId, token).ConfigureAwait(false))
            .Match(Success, static error => Failure<bool>(error.Message));

    /// <summary>Deletes an achievement and reports any surviving achievements that reference it.</summary>
    public Task<Result<bool, AchievementDeletionError>> DeleteWithConflictAsync(
        ContextId contextId, AchievementId achievementId, CancellationToken token = default)
        => DeleteResourceAsync($"contexts/{contextId}/achievements/{achievementId}", $"achievement {achievementId}",
            token);

    private async Task<Result<bool, AchievementDeletionError>> DeleteResourceAsync(
        string path, string resource, CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, path);
        message.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(message, token).ConfigureAwait(false);

        return await AchievementDeletionClient.ReadAsync(response, jsonOptions, resource, token)
            .ConfigureAwait(false);
    }

    private async Task<Result<T?>> SendAsync<T>(
        HttpMethod method, string path, object? request, bool requireMembership = false,
        CancellationToken token = default)
        where T : class
    {
        using var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = authenticationHeader;
        if (request is not null)
            message.Content = JsonContent.Create(request, options: jsonOptions);

        using var response = await httpClient.SendAsync(message, token).ConfigureAwait(false);
        var content = response.Content;

        return response.StatusCode switch
        {
            HttpStatusCode.NoContent => Success<T?>(null),
            HttpStatusCode.NotFound when !requireMembership => Success<T?>(null),
            HttpStatusCode.BadRequest or HttpStatusCode.Conflict when (await TryAsync(
                    () => content.ReadFromJsonAsync<ProblemDetails>(jsonOptions, token), token).ConfigureAwait(false))
                .Match(static ProblemDetails? (problem) => problem, static _ => null) is { } details
                => Failure<T?>(details.GetMessage()),
            _ when response.IsSuccessStatusCode
                => await TryAsync(() => content.ReadFromJsonAsync<T>(jsonOptions, token), token).ConfigureAwait(false),
            _ => Failure<T?>($"Failed to {method} {path}: {(int)response.StatusCode} ({response.ReasonPhrase})")
        };
    }

    /// <summary>Replaces the achievement cover with a square PNG image up to 2 MiB and 1024 pixels per side.</summary>
    /// <param name="contextId">Context containing the achievement.</param>
    /// <param name="achievementId">Achievement to update.</param>
    /// <param name="png">The PNG image stream. The request disposes the stream after sending it.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result indicating whether the cover was uploaded.</returns>
    public Task<Result> UploadCoverAsync(
        ContextId contextId, AchievementId achievementId, Stream png, CancellationToken token = default)
        => httpClient.UploadImageAsync($"contexts/{contextId}/achievements/{achievementId}/cover", png, "cover.png",
            "image/png", authenticationHeader, jsonOptions, "achievement cover",
            $"Achievement {achievementId} not found in context {contextId}.", token);

    public Uri GetCoverUrl(AchievementId achievementId) => new(cdnBaseUri, $"achievements/{achievementId}/cover.png");
}