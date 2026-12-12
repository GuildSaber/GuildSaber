using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.LegacyGuildSaber.Models;
using GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;

namespace GuildSaber.Common.Services.LegacyGuildSaber;

public class LegacyGuildSaberApi(HttpClient httpClient)
{
    private const string ApiLink = "https://api-legacy.guildsaber.com/";

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new BeatSaverKeyJsonConverter(),
            new SongHashJsonConverter(),
            new LegacyCategoryJsonConverter(),
            new LegacyLevelJsonConverter()
        }
    };

    /// <summary>
    /// Generic options for paginated requests with sorting and ordering capabilities.
    /// </summary>
    /// <typeparam name="TSortBy">The enum type defining available sort fields.</typeparam>
    public record struct PaginatedRequestOptions<TSortBy>(
        int Page = 1,
        int PageSize = 8,
        int MaxPage = int.MaxValue,
        TSortBy SortBy = default,
        bool Reverse = false
    ) where TSortBy : struct, Enum
    {
        public static readonly PaginatedRequestOptions<TSortBy> Default = new();
    }

    private readonly record struct LeaderboardScore(EState State, int BaseScore, string UnixTimeSet);
    private readonly record struct MapLeaderboard(LeaderboardScore? PlayerScore);

    private static Uri GetRankedDifficultiesUrl(int guildId, PaginatedRequestOptions<RankedMapsSortBy> requestOptions)
        => new(
            $"{ApiLink}rankedmaps/data/all?guild-id={guildId}&page={requestOptions.Page}"
            + $"&countperpage={requestOptions.PageSize}&sort={(int)requestOptions.SortBy}&reverse={requestOptions.Reverse}",
            UriKind.Absolute
        );

    private static Uri GetRankingLevelsUrl(int guildId, int? categoryId = null)
        => new(
            categoryId is null
                ? $"{ApiLink}levels/data/all?guild-id={guildId}"
                : $"{ApiLink}levels/data/all?guild-id={guildId}&category-id={categoryId}",
            UriKind.Absolute
        );

    /// <summary>
    /// Asynchronously retrieves ranked maps for a guild with customizable pagination, sorting, and ordering.
    /// </summary>
    /// <param name="guildId">The ID of the guild whose ranked maps to retrieve.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancels page downloads and rate-limit waits.</param>
    /// <returns>One result per page. A failed or incomplete page ends enumeration with a failure.</returns>
    public async IAsyncEnumerable<Result<PagedRankedDifficulties.RankedMapData[]>> GetGuildRankedMaps(
        GuildId guildId, PaginatedRequestOptions<RankedMapsSortBy> requestOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        int? total = null;
        var seen = new HashSet<int>();
        while (requestOptions.Page <= requestOptions.MaxPage)
        {
            var url = GetRankedDifficultiesUrl(guildId, requestOptions);
            if (!(await GetRankedPageAsync(url, token)).TryGetValue(out var page, out var error))
            {
                yield return Failure<PagedRankedDifficulties.RankedMapData[]>(error);
                yield break;
            }

            // The importer removes unseen rankings only after a complete enumeration. A repeated page,
            // changing total or truncated response must not be mistaken for the end of the catalog.
            var number = requestOptions.Page;
            if (page is not { Metadata: { } metadata, RankedMaps: { } maps }
                || metadata.Page != number || metadata.CountPerPage != requestOptions.PageSize
                || metadata.TotalCount < 0 || total.HasValue && total != metadata.TotalCount
                || maps.Length != Math.Clamp(metadata.TotalCount - (number - 1L) * metadata.CountPerPage,
                    0, metadata.CountPerPage)
                || maps.Any(map => map.Difficulties is null || !seen.Add(map.MapId)))
            {
                yield return Failure<PagedRankedDifficulties.RankedMapData[]>(
                    $"Incomplete ranked map catalog for guild {guildId} at page {number}.");
                yield break;
            }

            total = metadata.TotalCount;
            yield return Success(maps);
            if ((long)number * metadata.CountPerPage >= total) yield break;
            requestOptions.Page++;
        }
    }

    private async Task<Result<PagedRankedDifficulties>> GetRankedPageAsync(Uri url, CancellationToken token)
    {
        try
        {
            for (var retries = 0;; retries++)
            {
                using var response = await httpClient.GetAsync(url, token);
                if (response.StatusCode == (HttpStatusCode)429 && retries < 8)
                {
                    await Task.Delay(TimeSpan.FromSeconds(4), token);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    return Failure<PagedRankedDifficulties>($"{response.StatusCode} {response.ReasonPhrase}");

                return await response.Content.ReadFromJsonAsync<PagedRankedDifficulties>(_jsonOptions, token)
                       ?? throw new JsonException("Expected a ranked map catalog.");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException ||
                                          exception is OperationCanceledException && !token.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            return Failure<PagedRankedDifficulties>(exception.Message);
        }
    }

    /// <summary>
    /// Asynchronously retrieves ranking levels for a guild from LegacyGuildSaber.
    /// </summary>
    /// <param name="guildId">The ID of the guild whose ranking levels to retrieve.</param>
    /// <param name="categoryId">Optional category ID to filter levels by category.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>
    /// A <see cref="Result{T}" /> containing an array of <see cref="RankingLevel" />.
    /// </returns>
    /// <remarks>
    /// The result will be:
    /// - Success with an array of ranking levels when data is available
    /// - Success with an empty array when no levels exist for the guild
    /// - Failure with an error message for HTTP errors
    /// </remarks>
    public Task<Result<RankingLevel[]>> GetRankingLevelsAsync(
        GuildId guildId, int? categoryId = null, CancellationToken token = default)
        => GetRankingDefinitionsAsync<RankingLevel>(GetRankingLevelsUrl(guildId, categoryId),
            static level => level.Id.Id, token);

    /// <summary>
    /// Asynchronously retrieves ranking categories for a guild from LegacyGuildSaber.
    /// </summary>
    /// <param name="guildId">The ID of the guild whose ranking categories to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>
    /// A <see cref="Result{T}" /> containing an array of <see cref="RankingCategory" />.
    /// </returns>
    /// <remarks>
    /// The result will be:
    /// - Success with an array of ranking Categories when data is available
    /// - Success with an empty array when no levels exist for the guild
    /// - Failure with an error message for HTTP errors
    /// </remarks>
    public Task<Result<RankingCategory[]>> GetRankingCategoriesAsync(
        GuildId guildId, CancellationToken token = default)
        => GetRankingDefinitionsAsync<RankingCategory>(
            new Uri($"{ApiLink}categories/data/all?guild-id={guildId}", UriKind.Absolute),
            static category => category.Id.Value, token);

    private async Task<Result<T[]>> GetRankingDefinitionsAsync<T>(
        Uri uri, Func<T, int> getId, CancellationToken token) where T : class
    {
        try
        {
            using var response = await httpClient.GetAsync(uri, token);
            if (!response.IsSuccessStatusCode)
                return Failure<T[]>($"{response.StatusCode} {response.ReasonPhrase}");

            if (await response.Content.ReadFromJsonAsync<T?[]>(_jsonOptions, token) is not { } definitions)
                return Failure<T[]>("Expected a JSON array of ranking definitions.");

            var ids = new HashSet<int>();
            foreach (var definition in definitions)
            {
                if (definition is null)
                    return Failure<T[]>("A ranking definition cannot be null.");

                var id = getId(definition);
                if (id < 0 || id == 0 && definition is RankingCategory || !ids.Add(id))
                    return Failure<T[]>($"Invalid or duplicate legacy ranking definition ID {id}.");
            }

            return Success<T[]>(definitions!);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException ||
                                          exception is OperationCanceledException && !token.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            return Failure<T[]>(exception.Message);
        }
    }

    public Task<Result<EState?>> GetRankedScoreStateAsync(
        GuildId guildId, BeatLeaderId? beatLeaderId, ScoreSaberId? scoreSaberId,
        string? blId, int? ssId, int unmodifiedScore, CancellationToken token = default)
        => GetOptionalAsync<EState>(
            $"{ApiLink}rankeddifficultyscores/state/by-identifiable-fields/{guildId}/{(ulong?)beatLeaderId ?? 0}/{blId ?? "0"}/{unmodifiedScore}"
            + $"?scoresaberid={scoreSaberId}&ssid={ssId}", token);

    // The state lookup only identifies a play by player, chart and score value. The leaderboard also supplies its timestamp.
    public async Task<Result<EState?>> GetRankedScoreStateByTimeAsync(
        GuildId guildId, BeatLeaderId? beatLeaderId, ScoreSaberId? scoreSaberId, SongHash hash, EDifficulty difficulty,
        string gameMode, int baseScore, DateTimeOffset setAt, CancellationToken token)
        => (await GetOptionalAsync<MapLeaderboard>(
                $"{ApiLink}leaderboards/map/by-hash/{hash}/{(int)difficulty}/{Uri.EscapeDataString(gameMode)}"
                + $"?guild-id={guildId}&page=1&countperpage=1&playerblid={beatLeaderId}&playerssid={scoreSaberId}",
                token))
            .Map(page =>
                page?.PlayerScore is { } play
                && play.BaseScore == baseScore
                && long.TryParse(play.UnixTimeSet, out var timestamp)
                && timestamp == setAt.ToUnixTimeSeconds()
                    ? play.State
                    : (EState?)null);

    private async Task<Result<T?>> GetOptionalAsync<T>(string url, CancellationToken token) where T : struct
    {
        try
        {
            using var response = await httpClient.GetAsync(url, token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return Success<T?>(null);
            if (!response.IsSuccessStatusCode)
                return Failure<T?>($"{response.StatusCode} {response.ReasonPhrase}");

            return Success(await response.Content.ReadFromJsonAsync<T?>(_jsonOptions, token));
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException
                                          || exception is OperationCanceledException && !token.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            return Failure<T?>(exception.Message);
        }
    }
}