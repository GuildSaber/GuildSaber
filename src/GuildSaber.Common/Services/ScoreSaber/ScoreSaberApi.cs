using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;

namespace GuildSaber.Common.Services.ScoreSaber;

public class ScoreSaberApi(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new ScoreSaberIdJsonConverter(),
            new ScoreSaberScoreIdJsonConverter(),
            new SSLeaderboardIdJsonConverter(),
            new SongHashJsonConverter()
        }
    };

    private static readonly JsonSerializerOptions _scoreDetailsOptions = new(_jsonOptions)
    {
        RespectNullableAnnotations = true
    };

    /// <summary>
    /// Generic options for paginated requests with sorting and ordering capabilities.
    /// </summary>
    /// <typeparam name="TSortBy">The enum type defining available sort fields.</typeparam>
    /// <param name="SortDirection">The sort direction for endpoints that support it.</param>
    public record struct PaginatedRequestOptions<TSortBy>(
        int Page = 1,
        int PageSize = 8,
        int MaxPage = int.MaxValue,
        TSortBy SortBy = default,
        SortDirection SortDirection = SortDirection.Desc
    ) where TSortBy : struct, Enum
    {
        public static readonly PaginatedRequestOptions<TSortBy> Default = new();
    }

    private Uri GetPlayerScoreUrl(ScoreSaberId playerId, PaginatedRequestOptions<PlayerScoresSortBy> requestOptions)
        => new(
            $"api/v2/players/{playerId}/scores?page={requestOptions.Page}&limit={requestOptions.PageSize}" +
            $"&sort={JsonNamingPolicy.CamelCase.ConvertName(requestOptions.SortBy.ToString())}&personalBest=all",
            UriKind.Relative
        );

    private Uri GetLeaderboardScoresUrl(
        SSLeaderboardId leaderboardId, PaginatedRequestOptions<LeaderboardScoresSortBy> requestOptions)
        => new(
            $"api/v2/leaderboards/{leaderboardId}/scores?page={requestOptions.Page}&limit={requestOptions.PageSize}" +
            $"&sort={JsonNamingPolicy.CamelCase.ConvertName(requestOptions.SortBy.ToString())}" +
            $"&sortDirection={JsonNamingPolicy.CamelCase.ConvertName(requestOptions.SortDirection.ToString())}",
            UriKind.Relative
        );

    /// <summary>
    /// Asynchronously retrieves a player's full scores with customizable pagination and sorting.
    /// </summary>
    /// <param name="playerId">The ScoreSaber ID of the player whose scores to retrieve.</param>
    /// <param name="requestOptions">Pagination and sorting settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>
    /// An async enumerable sequence of <see cref="Result{T}" /> containing nullable arrays of
    /// <see cref="PlayerScore" />.
    /// </returns>
    /// <remarks>
    /// Each successful result contains:
    /// - A page of scores when data is available
    /// - An empty array when no more data is available (HTTP 2XX)
    /// - Null when the player doesn't exist (HTTP 404)
    /// Enumeration stops automatically after the last page, or after receiving null, an empty array, or an error.
    /// ScoreSaber doesn't expose sortDirection for player scores. Use Recent or Oldest for chronological ordering.
    /// </remarks>
    public async IAsyncEnumerable<Result<PlayerScore[]?>> GetPlayerScores(
        ScoreSaberId playerId, PaginatedRequestOptions<PlayerScoresSortBy> requestOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (requestOptions.Page <= requestOptions.MaxPage)
        {
            var result = await Try(async () =>
            {
                using var response = await httpClient.GetAsync(GetPlayerScoreUrl(playerId, requestOptions), token);

                if (response.StatusCode == HttpStatusCode.NotFound) return null;

                var scores = await response.EnsureSuccessStatusCode().Content
                    .ReadFromJsonAsync<ScoreCollection<PlayerScore>>(_jsonOptions, token);

                return scores is { Data: not null, Metadata: not null }
                    ? scores
                    : throw new JsonException("Expected a ScoreSaber player score page.");
            }, exception =>
                $"Failed to retrieve scores of player {playerId} at page {requestOptions.Page}: {exception.Message}");

            token.ThrowIfCancellationRequested();
            requestOptions.Page++;
            yield return result.Map(static page => page?.Data);

            if (!result.TryGetValue(out var page) || page is null or { Data: [] }
                                                  || requestOptions.Page > page.Metadata.TotalPages)
                yield break;
        }
    }

    /// <summary>
    /// Asynchronously retrieves a leaderboard's scores with customizable pagination, sorting, and ordering.
    /// </summary>
    /// <param name="leaderboardId">The ScoreSaber ID of the leaderboard whose scores to retrieve.</param>
    /// <param name="requestOptions">Pagination and sorting settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <remarks>
    /// Each successful result contains:
    /// - A page of scores when data is available
    /// - An empty array when no scores are available, including unknown leaderboard IDs (HTTP 2XX)
    /// - Null when the endpoint returns HTTP 404
    /// Enumeration stops automatically after the last page, or after receiving null, an empty array, or an error.
    /// </remarks>
    public async IAsyncEnumerable<Result<Score[]?>> GetLeaderboardScores(
        SSLeaderboardId leaderboardId, PaginatedRequestOptions<LeaderboardScoresSortBy> requestOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (requestOptions.Page <= requestOptions.MaxPage)
        {
            var result = await Try(async () =>
            {
                using var response = await httpClient.GetAsync(GetLeaderboardScoresUrl(leaderboardId, requestOptions),
                    token);
                return response.StatusCode == HttpStatusCode.NotFound
                    ? null
                    : await response.EnsureSuccessStatusCode().Content
                        .ReadFromJsonAsync<ScoreCollection<Score>>(_jsonOptions, token);
            }, exception =>
                $"Failed to retrieve scores of leaderboard {leaderboardId} at page {requestOptions.Page}: {exception.Message}");

            token.ThrowIfCancellationRequested();
            requestOptions.Page++;
            yield return result.Map(static page => page?.Data);

            if (!result.TryGetValue(out var page)
                || page is null or { Data: [] }
                || requestOptions.Page > page.Metadata.TotalPages)
                yield break;
        }
    }

    public async Task<Result<ScoreDetails?>> GetScoreAsync(ScoreSaberScoreId scoreId, CancellationToken token)
    {
        var result = await Try(async () =>
        {
            using var response = await httpClient.GetAsync($"api/v2/scores/{scoreId}", token);

            if (response.StatusCode == HttpStatusCode.NotFound) return null;

            var details = await response.EnsureSuccessStatusCode().Content
                .ReadFromJsonAsync<ScoreDetails>(_scoreDetailsOptions, token);

            return details is not null && details.Score.Id == scoreId
                ? details
                : throw new JsonException($"Expected ScoreSaber score {scoreId}.");
        }, exception => $"Failed to retrieve ScoreSaber score {scoreId}: {exception.Message}");

        token.ThrowIfCancellationRequested();

        return result;
    }

    public async Task<Result<ScoreStats?>> GetScoreStatisticsAsync(ScoreSaberScoreId scoreId, CancellationToken token)
    {
        var result = await Try(async () =>
        {
            using var response = await httpClient.GetAsync($"api/v2/scores/{scoreId}/stats", token);

            return response.StatusCode == HttpStatusCode.NotFound
                ? null
                : await response.EnsureSuccessStatusCode().Content
                    .ReadFromJsonAsync<ScoreStats>(_scoreDetailsOptions, token);
        }, exception => $"Failed to retrieve statistics for ScoreSaber score {scoreId}: {exception.Message}");

        token.ThrowIfCancellationRequested();

        return result;
    }

    public async Task<Result<Leaderboard?>> GetLeaderboardInfoAsync(
        SongHash hash, EDifficulty difficulty, SSGameMode gameMode, CancellationToken token = default)
        => await Try(async () =>
        {
            using var response = await httpClient.GetAsync(
                $"api/v2/leaderboards/hash/{hash}/{Uri.EscapeDataString(gameMode)}/{(int)difficulty}", token);
            return response.StatusCode == HttpStatusCode.NotFound
                ? null
                : await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Leaderboard>(_jsonOptions, token);
        }, exception =>
        {
            token.ThrowIfCancellationRequested();
            return
                $"Failed to retrieve leaderboard info from ScoreSaber for hash {hash}, difficulty {difficulty}, game mode {gameMode}: {exception.Message}";
        });

    public async Task<Result<bool>> PlayerExistsAsync(ScoreSaberId scoreSaberId, CancellationToken token = default)
        => await httpClient.GetAsync($"api/v2/players/{scoreSaberId}/basic", token) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success(false),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<bool>($"Failed to check existence of player {scoreSaberId}: {statusCode} {reasonPhrase}"),
            _ => Success(true)
        };
}