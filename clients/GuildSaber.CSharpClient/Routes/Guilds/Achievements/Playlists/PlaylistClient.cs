using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Common.Result;
using static GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistRequests;
using static GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds.Achievements.Playlists;

/// <summary>
/// Client for interacting with playlist endpoints.
/// </summary>
public sealed class PlaylistClient(
    HttpClient httpClient,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    public JsonSerializerOptions JsonOptions => jsonOptions;

    public readonly record struct AchievementWithPlaylist(
        AchievementResponses.AchievementView Achievement,
        Playlist? Playlist
    );

    /// <summary>
    /// Gets the playlist for an achievement by its ID.
    /// </summary>
    /// <param name="achievementId">The ID of the achievement to retrieve the playlist for.</param>
    /// <param name="filter">The filter to apply to the playlist.</param>
    /// <param name="playerId">Optional player ID for personalized playlist data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the playlist if found, or null if not found.</returns>
    public async Task<Result<Playlist?>> GetByAchievementIdAsync(
        AchievementId achievementId, PlaylistFilter filter, PlayerId? playerId,
        CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get,
            $"achievements/{achievementId}/playlist?filter={filter}{(playerId is null ? "" : $"&playerId={playerId}")}");
        message.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);
        return response switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<Playlist?>(null),
            { IsSuccessStatusCode: true, Content: var content } => (await TryAsync(() => content
                    .ReadFromJsonAsync<Playlist?>(jsonOptions, cancellationToken), cancellationToken)
                .ConfigureAwait(false)).Map(static (playlist, source) =>
                // A loopback sync URL points back to the headset. Use the address that served this playlist.
                source is not null && playlist is { CustomData.SyncURL: { } syncUrl } value
                                   && Uri.TryCreate(syncUrl, UriKind.Absolute, out var sync) && sync.IsLoopback
                    ? value with { CustomData = new PlaylistCustomData(source.AbsoluteUri) }
                    : playlist, message.RequestUri),
            _ => Failure<Playlist?>(
                $"Failed to retrieve playlist for achievement {achievementId}: {(int)response.StatusCode} ({response.ReasonPhrase})")
        };
    }

    public async Task<Result<IEnumerable<AchievementWithPlaylist>>> GetAsync(
        AchievementResponses.AchievementView[] achievements, PlaylistFilter filter, PlayerId? playerId,
        CancellationToken cancellationToken = default)
        => (await Task.WhenAll(achievements.Where(PlaylistUtilities.HasPlaylist).Select(async achievement =>
                    await GetByAchievementIdAsync(achievement.Id, filter, playerId, cancellationToken)
                        .Map(static (playlist, achievement) => new AchievementWithPlaylist(achievement, playlist),
                            achievement)))
                .ConfigureAwait(false))
            .Reduce();
}