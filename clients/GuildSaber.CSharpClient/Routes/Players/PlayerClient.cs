using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Api.Shared;
using static GuildSaber.Api.Features.Players.Http.PlayerResponses;

namespace GuildSaber.CSharpClient.Routes.Players;

/// <summary>
/// Client for interacting with player endpoints.
/// </summary>
public sealed class PlayerClient(
    HttpClient httpClient,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    private Uri GetPlayersUrl(string? search, PaginatedRequestOptions<PlayerRequests.EPlayerSorter> requestOptions)
        => new(
            $"players?{(search is null ? "" : $"search={search}&")}page={requestOptions.Page}&pageSize={requestOptions.PageSize}"
            +
            $"&order={requestOptions.Order}&sortBy={requestOptions.SortBy}",
            UriKind.Relative
        );

    /// <summary>
    /// Gets a player by their ID.
    /// </summary>
    /// <param name="playerId">The ID of the player to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the player if found, or null if not found.</returns>
    public async Task<Result<Player?>> GetByIdAsync(PlayerId playerId, CancellationToken token = default)
        => await httpClient.GetAsync($"players/{playerId}", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<Player?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<Player?>(
                    $"Failed to retrieve player with ID {playerId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<Player?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>
    /// Gets extended player information by their ID.
    /// </summary>
    /// <param name="playerId">The ID of the player to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the extended player info if found, or null if not found.</returns>
    public async Task<Result<PlayerExtended?>> GetExtendedByIdAsync(
        PlayerId playerId, CancellationToken token = default)
        => await httpClient.GetAsync($"players/{playerId}/extended", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<PlayerExtended?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<PlayerExtended?>(
                    $"Failed to retrieve player extended with ID {playerId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<PlayerExtended?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>
    /// Gets the currently authenticated player.
    /// </summary>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the current player if authenticated, or null if unauthorized or not found.</returns>
    public async Task<Result<Player?>> GetAtMeAsync(CancellationToken token = default)
        => await httpClient.SendAsync(new HttpRequestMessage(HttpMethod.Get, "players/@me")
            {
                Headers = { Authorization = authenticationHeader }
            }, token).ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.NotFound }
                    => Success<Player?>(null),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<Player?>(
                        $"Failed to retrieve current player, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<Player?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
            };

    /// <summary>
    /// Gets extended information for the currently authenticated player.
    /// </summary>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the extended player info if authenticated, or null if unauthorized or not found.</returns>
    public async Task<Result<PlayerExtended?>> GetExtendedAtMeAsync(CancellationToken token = default)
        => await httpClient.SendAsync(new HttpRequestMessage(HttpMethod.Get, "players/@me/extended")
            {
                Headers = { Authorization = authenticationHeader }
            }, token).ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.NotFound }
                    => Success<PlayerExtended?>(null),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<PlayerExtended?>(
                        $"Failed to retrieve current player extended, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<PlayerExtended?>(jsonOptions, token), token).ConfigureAwait(false)
            };

    /// <summary>
    /// Looks up a player's ID by their linked Discord account ID.
    /// </summary>
    /// <param name="discordId">The Discord ID to look up.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the player ID if found, or null if not found.</returns>
    public async Task<Result<PlayerId?>> LookupPlayerIdByDiscordIdAsync(
        DiscordId discordId, CancellationToken token = default)
        => await httpClient.GetAsync($"players/lookup/discord/{discordId}", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<PlayerId?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<PlayerId?>(
                    $"Failed to lookup player by Discord ID {discordId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<PlayerId?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>
    /// Looks up a player by their linked game platform ID.
    /// </summary>
    /// <param name="platformAccountId">A Steam, Meta PC, BeatLeader Quest or 19-digit native ScoreSaber ID.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the player ID if found, or null if not found.</returns>
    public async Task<Result<PlayerId?>> LookupPlayerIdByPlatformAccountIdAsync(
        PlatformAccountId platformAccountId, CancellationToken token = default)
        => await httpClient.GetAsync($"players/lookup/platform/{platformAccountId}", token)
                .ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.NotFound } => Success<PlayerId?>(null),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<PlayerId?>(
                        $"Failed to look up player by platform ID {platformAccountId}, " +
                        $"status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<PlayerId?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
            };

    /// <summary>
    /// Deletes a player.
    /// </summary>
    /// <param name="playerId">The ID of the player to delete.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result indicating success (true) or not found (false).</returns>
    public async Task<Result<bool>> DeleteAsync(PlayerId playerId, CancellationToken token = default)
        => await httpClient.SendAsync(
                new HttpRequestMessage(HttpMethod.Delete, $"players/{playerId}")
                {
                    Headers = { Authorization = authenticationHeader }
                }, token).ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.NoContent } => Success(true),
                { StatusCode: HttpStatusCode.NotFound } => Success(false),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<bool>(
                        $"Failed to delete player {playerId}: {(int)statusCode} ({reasonPhrase})"),
                _ => Success(true)
            };

    /// <summary>
    /// Gets a paginated list of players with optional search filtering.
    /// </summary>
    /// <param name="search">Optional search term to filter players by name.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing a paginated list of players.</returns>
    public async Task<Result<PagedList<Player>>> GetAsync(
        string? search, PaginatedRequestOptions<PlayerRequests.EPlayerSorter> requestOptions,
        CancellationToken token = default)
        => await httpClient.GetAsync(GetPlayersUrl(search, requestOptions), token).ConfigureAwait(false) switch
        {
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<PagedList<Player>>(
                    $"Failed to retrieve Players at page {requestOptions.Page}: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<PagedList<Player>>(jsonOptions, cancellationToken: token), token)
                .ConfigureAwait(false)
        };

    /// <summary>
    /// Asynchronously retrieves Players with customizable pagination, sorting, and ordering.
    /// </summary>
    /// <param name="search">Optional search term to filter Players by name.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>
    /// An async enumerable sequence of <see cref="Result{T}" /> containing nullable arrays of
    /// <see cref="Player" />.
    /// </returns>
    /// <remarks>
    /// Each successful result contains:
    /// - A page of Players when data is available
    /// - An empty array when no more data is available (HTTP 2XX)
    /// Enumeration stops automatically after receiving null, an empty array, or an error.
    /// </remarks>
    public async IAsyncEnumerable<Result<Player[]>> GetAsyncEnumerable(
        string? search,
        PaginatedRequestOptions<PlayerRequests.EPlayerSorter> requestOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (requestOptions.Page <= requestOptions.MaxPage)
        {
            var url = GetPlayersUrl(search, requestOptions);
            var response = await httpClient.GetAsync(url, token).ConfigureAwait(false);
            requestOptions.Page++;

            Result<Player[]> result;
            yield return result = response switch
            {
                { IsSuccessStatusCode: false } => Failure<Player[]>(
                    $"Failed to retrieve Players at page {requestOptions.Page - 1}" +
                    $": {response.StatusCode} {response.ReasonPhrase}"),
                _ => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<Player>>(jsonOptions, token), token)
                    .Map(Player[] (parsed) => parsed.Data)
                    .ConfigureAwait(false)
            };

            if (result is { IsFailure: true } or { Value: null or [] })
                yield break;
        }
    }
}