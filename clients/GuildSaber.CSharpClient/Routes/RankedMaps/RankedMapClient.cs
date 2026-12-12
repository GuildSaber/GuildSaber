using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Shared;
using ERankedScoreType = GuildSaber.Api.Features.RankedScores.Http.RankedScoreRequests.ERankedScoreType;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapRequests;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapResponses;

namespace GuildSaber.CSharpClient.Routes.RankedMaps;

/// <summary>
/// Client for interacting with ranked map endpoints.
/// </summary>
public class RankedMapClient(
    HttpClient httpClient,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    private static Uri GetRankedMapUrl(
        ContextId contextId, Filters filters, PaginatedRequestOptions<ERankedMapSorter> options)
        => GetPageUrl($"contexts/{contextId}/ranked-maps", filters, options);

    private static Uri GetRankedMapWithScoresUrl(
        ContextId contextId, PlayerId? playerId, Filters filters, PaginatedRequestOptions<ERankedMapSorter> options)
        => GetPageUrl($"contexts/{contextId}/ranked-maps/with-scores/{(playerId is null ? "@me" : playerId)}",
            filters, options);

    private static Uri GetPageUrl(string path, Filters filters, PaginatedRequestOptions<ERankedMapSorter> options)
    {
        var url =
            $"{path}?page={options.Page}&pageSize={options.PageSize}&order={options.Order}&sortBy={options.SortBy}";
        if (!string.IsNullOrWhiteSpace(filters.Search))
            url += $"&search={Uri.EscapeDataString(filters.Search)}";
        if (filters.RankedScoreTypes is not ERankedScoreType.None)
            url += $"&rankedScoreTypes={(int)filters.RankedScoreTypes}";
        if (filters.IncludeMapsWithoutScore) url += "&includeMapsWithoutScore=true";
        AddNumber("difficultyStarFrom", filters.DifficultyStarFrom);
        AddNumber("difficultyStarTo", filters.DifficultyStarTo);
        AddNumber("accuracyStarFrom", filters.AccuracyStarFrom);
        AddNumber("accuracyStarTo", filters.AccuracyStarTo);
        AddNumber("durationSecFrom", filters.DurationSecFrom);
        AddNumber("durationSecTo", filters.DurationSecTo);
        AddNumber("bpmFrom", filters.BpmFrom);
        AddNumber("bpmTo", filters.BpmTo);
        if (filters.NeedConfirmation is { } needConfirmation) url += $"&needConfirmation={needConfirmation}";
        if (filters.CategoryIds is { Length: > 0 } ids)
            url += $"&categoryIds={string.Join("&categoryIds=", ids)}&matchAnyCategory={filters.MatchAnyCategory}";

        return new Uri(url, UriKind.Relative);

        void AddNumber(string name, float? value)
        {
            if (value is { } number) url += $"&{name}={number.ToString(CultureInfo.InvariantCulture)}";
        }
    }

    private static Uri GetRankedMapByIdWithScoresUrl(long rankedMapId, PlayerId? playerId)
        => new($"ranked-maps/{rankedMapId}/with-scores/{(playerId is null ? "@me" : playerId)}", UriKind.Relative);

    /// <summary>
    /// Gets a ranked map by its ID.
    /// </summary>
    /// <param name="id">The ID of the ranked map to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the ranked map if found, or null if not found.</returns>
    public async Task<Result<RankedMap?>> GetByIdAsync(RankedMapId id, CancellationToken token = default)
        => await httpClient.GetAsync(new Uri($"ranked-maps/{id}", UriKind.Relative), authenticationHeader, token)
                .ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.NotFound } => Success<RankedMap?>(null),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<RankedMap?>(
                        $"Failed to retrieve ranked map with ID {id}, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<RankedMap>(jsonOptions, token), token)
                    .ConfigureAwait(false)
            };

    /// <summary>
    /// Gets a ranked map by its ID with point scores for a specific player.
    /// </summary>
    /// <param name="rankedMapId">The ID of the ranked map to retrieve.</param>
    /// <param name="playerId">The player identifier.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the ranked map with scores if found, or null if not found.</returns>
    public async Task<Result<RankedMapWithScores?>> GetByIdWithScoresAsync(
        RankedMapId id,
        PlayerId playerId,
        CancellationToken token = default)
        => await httpClient.GetAsync(GetRankedMapByIdWithScoresUrl(id, playerId), authenticationHeader, token)
                .ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.NotFound } => Success<RankedMapWithScores?>(null),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<RankedMapWithScores?>(
                        $"Failed to retrieve ranked map with ID {id} and point scores for player {playerId}, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<RankedMapWithScores>(jsonOptions, cancellationToken: token), token)
                    .ConfigureAwait(false)
            };

    /// <summary>
    /// Gets a ranked map by its ID with point scores for the current user (@me).
    /// </summary>
    /// <param name="id">The ID of the ranked map to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the ranked map with scores for @me if found, or null if not found.</returns>
    public async Task<Result<RankedMapWithScores?>> GetByIdWithScoresAtMeAsync(
        RankedMapId id,
        CancellationToken token = default)
        => await httpClient.SendAsync(new HttpRequestMessage(
                    HttpMethod.Get, GetRankedMapByIdWithScoresUrl(id, null))
                {
                    Headers = { Authorization = authenticationHeader }
                }, token)
                .ConfigureAwait(false) switch
            {
                { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.NotFound }
                    => Success<RankedMapWithScores?>(null),
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<RankedMapWithScores?>(
                        $"Failed to retrieve ranked map with ID {id} and point scores for @me, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<RankedMapWithScores>(jsonOptions, cancellationToken: token), token)
                    .ConfigureAwait(false)
            };

    /// <summary>
    /// Gets a paginated list of ranked maps for a specific context with optional search filtering.
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="requestFilters">Filters to apply to the ranked map request.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing a paginated list of ranked maps.</returns>
    public async Task<Result<PagedList<RankedMapSimple>>> GetAsync(
        ContextId contextId,
        Filters requestFilters,
        PaginatedRequestOptions<ERankedMapSorter> requestOptions,
        CancellationToken token = default)
        => await httpClient.GetAsync(GetRankedMapUrl(contextId, requestFilters, requestOptions), token)
                .ConfigureAwait(false) switch
            {
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<PagedList<RankedMapSimple>>(
                        $"Failed to retrieve ranked maps for context ID {contextId}, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<RankedMapSimple>>(jsonOptions, token), token)
                    .ConfigureAwait(false)
            };

    /// <summary>
    /// Gets a paginated list of ranked maps with point scores for a specific player.
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="playerId">The player identifier.</param>
    /// <param name="requestFilters">Filters to apply to the ranked map request.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing a paginated list of ranked maps with score.</returns>
    public async Task<Result<PagedList<RankedMapWithScores>>> GetWithScoresAsync(
        ContextId contextId,
        PlayerId playerId,
        Filters requestFilters,
        PaginatedRequestOptions<ERankedMapSorter> requestOptions,
        CancellationToken token = default)
        => await httpClient.GetAsync(GetRankedMapWithScoresUrl(contextId, playerId, requestFilters, requestOptions),
                    authenticationHeader, token)
                .ConfigureAwait(false) switch
            {
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<PagedList<RankedMapWithScores>>(
                        $"Failed to retrieve ranked maps with point scores for context ID {contextId} and player {playerId}, status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<RankedMapWithScores>>(jsonOptions, token), token)
                    .ConfigureAwait(false)
            };

    /// <summary>
    /// Gets a paginated list of ranked maps with point scores for the current user (@me).
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="requestFilters">Filters to apply to the ranked map request.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing a paginated list of ranked maps with score for @me.</returns>
    public async Task<Result<PagedList<RankedMapWithScores>>> GetWithScoresAtMeAsync(
        ContextId contextId,
        Filters requestFilters,
        PaginatedRequestOptions<ERankedMapSorter> requestOptions,
        CancellationToken token = default)
        => await httpClient.SendAsync(new HttpRequestMessage(HttpMethod.Get,
                GetRankedMapWithScoresUrl(contextId, null, requestFilters, requestOptions))
            {
                Headers = { Authorization = authenticationHeader }
            }, token).ConfigureAwait(false) switch
            {
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<PagedList<RankedMapWithScores>>(
                        $"Failed to retrieve ranked maps with point score for context ID {contextId} (@me), status code: {(int)statusCode} ({reasonPhrase})"),
                var response => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<RankedMapWithScores>>(jsonOptions, token), token)
                    .ConfigureAwait(false)
            };

    /// <summary>
    /// Asynchronously retrieves ranked maps with automatic pagination.
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="requestFilters">Filters to apply to the ranked map request.</param>
    /// <param name="pageOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>
    /// An async enumerable sequence of <see cref="Result{T}" /> containing arrays of <see cref="RankedMap" />.
    /// </returns>
    /// <remarks>
    /// Each successful result contains:
    /// - A page of ranked maps when data is available
    /// - An empty array when no more data is available (HTTP 2XX)
    /// Enumeration stops automatically after receiving an empty array or an error.
    /// </remarks>
    public async IAsyncEnumerable<Result<RankedMapSimple[]>> GetAsyncEnumerable(
        ContextId contextId,
        Filters requestFilters,
        PaginatedRequestOptions<ERankedMapSorter> pageOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (pageOptions.Page <= pageOptions.MaxPage)
        {
            var url = GetRankedMapUrl(contextId, requestFilters, pageOptions);
            var response = await httpClient.GetAsync(url, token).ConfigureAwait(false);
            pageOptions.Page++;

            Result<RankedMapSimple[]> result;
            yield return result = response switch
            {
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<RankedMapSimple[]>(
                        $"Failed to retrieve ranked maps for context ID {contextId} at page {pageOptions.Page}" +
                        $": {(int)statusCode} ({reasonPhrase})"),
                _ => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<RankedMapSimple>>(jsonOptions, token), token)
                    .Map(RankedMapSimple[] (parsed) => parsed.Data)
                    .ConfigureAwait(false)
            };

            if (result is { IsFailure: true } or { Value: null or [] })
                yield break;
        }
    }

    /// <summary>
    /// Asynchronously retrieves ranked maps with point scores for a specific player, with automatic pagination.
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="playerId">The player identifier.</param>
    /// <param name="requestFilters">Filters to apply to the ranked map request.</param>
    /// <param name="pageOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>
    /// An async enumerable sequence of <see cref="Result{T}" /> containing arrays of
    /// <see cref="RankedMapResponses.RankedMapWithScores" />.
    /// </returns>
    public async IAsyncEnumerable<Result<RankedMapWithScores[]>> GetAsyncWithScoresEnumerable(
        ContextId contextId,
        PlayerId playerId,
        Filters requestFilters,
        PaginatedRequestOptions<ERankedMapSorter> pageOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (pageOptions.Page <= pageOptions.MaxPage)
        {
            var url = GetRankedMapWithScoresUrl(contextId, playerId, requestFilters, pageOptions);
            var response = await httpClient.GetAsync(url, authenticationHeader, token).ConfigureAwait(false);
            pageOptions.Page++;

            Result<RankedMapWithScores[]> result;
            yield return result = response switch
            {
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<RankedMapWithScores[]>(
                        $"Failed to retrieve ranked maps with point scores for context ID {contextId} and player {playerId} at page {pageOptions.Page}: {(int)statusCode} ({reasonPhrase})"),
                _ => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<RankedMapWithScores>>(jsonOptions, token), token)
                    .Map(RankedMapWithScores[] (parsed) => parsed.Data)
                    .ConfigureAwait(false)
            };

            if (result is { IsFailure: true } or { Value: null or [] })
                yield break;
        }
    }

    /// <summary>
    /// Asynchronously retrieves ranked maps with scores for the current user (@me), with automatic pagination.
    /// </summary>
    /// <param name="contextId">The context identifier.</param>
    /// <param name="requestFilters">Filters to apply to the ranked map request.</param>
    /// <param name="pageOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>
    /// An async enumerable sequence of <see cref="Result{T}" /> containing arrays of
    /// <see cref="RankedMapResponses.RankedMapWithScores" />.
    /// </returns>
    public async IAsyncEnumerable<Result<RankedMapWithScores[]>> GetAsyncWithScoresAtMeEnumerable(
        ContextId contextId,
        Filters requestFilters,
        PaginatedRequestOptions<ERankedMapSorter> pageOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (pageOptions.Page <= pageOptions.MaxPage)
        {
            var url = GetRankedMapWithScoresUrl(contextId, null, requestFilters, pageOptions);
            var response = await httpClient.SendAsync(new HttpRequestMessage(HttpMethod.Get, url)
            {
                Headers = { Authorization = authenticationHeader }
            }, token).ConfigureAwait(false);
            pageOptions.Page++;

            Result<RankedMapWithScores[]> result;
            yield return result = response switch
            {
                { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                    => Failure<RankedMapWithScores[]>(
                        $"Failed to retrieve ranked maps with scores for context ID {contextId} (@me) at page {pageOptions.Page}: {(int)statusCode} ({reasonPhrase})"),
                _ => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<RankedMapWithScores>>(jsonOptions, token), token)
                    .Map(RankedMapWithScores[] (parsed) => parsed.Data)
                    .ConfigureAwait(false)
            };

            if (result is { IsFailure: true } or { Value: null or [] })
                yield break;
        }
    }
}