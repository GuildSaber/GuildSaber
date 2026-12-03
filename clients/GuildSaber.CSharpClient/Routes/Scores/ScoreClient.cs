using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Shared;
using static GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http.ScoreVerdictRequests;
using static GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http.ScoreVerdictResponses;
using static GuildSaber.Api.Features.Scores.Http.ScoreResponses;

namespace GuildSaber.CSharpClient.Routes.Scores;

/// <summary>
/// Client for interacting with score endpoints.
/// </summary>
public sealed class ScoreClient(
    HttpClient httpClient,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    /// <summary>
    /// Gets score statistics for a score.
    /// </summary>
    /// <param name="scoreId">The score identifier.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the score statistics if found, or null if not found.</returns>
    public async Task<Result<ScoreStatistics?>> GetStatisticsAsync(
        ScoreId scoreId,
        CancellationToken token = default)
        => await ReadJsonAsync<ScoreStatistics>(httpClient.GetAsync($"scores/{scoreId}/statistics", token),
            response => response.StatusCode switch
            {
                HttpStatusCode.NotFound => Success<ScoreStatistics?>(null),
                var status => Failure<ScoreStatistics?>(
                    $"Failed to retrieve score statistics for score {scoreId}: {(int)status} ({response.ReasonPhrase})")
            }, token).ConfigureAwait(false);

    public async Task<Result<PagedList<ScoreReview>>> GetReviewsAsync(
        ContextId contextId,
        ReviewStatus status,
        int page = 1,
        int pageSize = 10,
        ScoreId? scoreId = null,
        CancellationToken token = default)
        => await ReadJsonAsync<PagedList<ScoreReview>>(httpClient.GetAsync(
                new Uri($"contexts/{contextId}/score-reviews?status={status}&page={page}&pageSize={pageSize}"
                        + (scoreId.HasValue ? $"&scoreId={scoreId}" : ""), UriKind.Relative),
                authenticationHeader, token),
            static response => Failure<PagedList<ScoreReview>>($"Could not load score reviews: {response.StatusCode}."),
            token).ConfigureAwait(false);

    public async Task<Result<ScoreVerdict?>> GetVerdictAsync(
        GuildId guildId, ScoreId scoreId, CancellationToken token = default)
        => await ReadJsonAsync<ScoreVerdict>(
            httpClient.GetAsync(VerdictUrl(guildId, scoreId), authenticationHeader, token),
            static response => response.StatusCode switch
            {
                HttpStatusCode.NotFound => Success<ScoreVerdict?>(null),
                var status => Failure<ScoreVerdict?>($"Could not read the guild verdict: {status}.")
            }, token).ConfigureAwait(false);

    /// <returns>False when the score is absent or another reviewer already set a verdict in create-only mode.</returns>
    public async Task<Result<bool>> SetVerdictAsync(
        GuildId guildId,
        ScoreId scoreId,
        ScoreVerdictDecision decision,
        bool createOnly = false,
        CancellationToken token = default)
        => await SendVerdictAsync(HttpMethod.Put, VerdictUrl(guildId, scoreId), new SetScoreVerdict(decision),
                createOnly, token).ConfigureAwait(false) switch
            {
                HttpStatusCode.Created or HttpStatusCode.NoContent => Success(true),
                HttpStatusCode.NotFound or HttpStatusCode.PreconditionFailed => Success(false),
                var status => Failure<bool>($"Could not set the guild verdict: {status}.")
            };

    public async Task<Result<bool>> RemoveVerdictAsync(
        GuildId guildId, ScoreId scoreId, CancellationToken token = default)
        => await SendVerdictAsync(HttpMethod.Delete, VerdictUrl(guildId, scoreId), token: token)
                .ConfigureAwait(false) switch
            {
                HttpStatusCode.NoContent => Success(true),
                HttpStatusCode.NotFound => Success(false),
                var status => Failure<bool>($"Could not reopen the score: {status}.")
            };

    private static Uri VerdictUrl(GuildId guildId, ScoreId scoreId)
        => new($"guilds/{guildId}/scores/{scoreId}/verdict", UriKind.Relative);

    private async Task<Result<T?>> ReadJsonAsync<T>(
        Task<HttpResponseMessage> request, Func<HttpResponseMessage, Result<T?>> onError, CancellationToken token)
    {
        using var response = await request.ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return onError(response);

        var content = response.Content;
        return await TryAsync(() => content.ReadFromJsonAsync<T>(jsonOptions, token), token).ConfigureAwait(false);
    }

    private async Task<HttpStatusCode> SendVerdictAsync(
        HttpMethod method, Uri uri, SetScoreVerdict? verdict = null, bool createOnly = false,
        CancellationToken token = default)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = authenticationHeader;
        if (verdict is not null)
            request.Content = JsonContent.Create(verdict, options: jsonOptions);
        if (createOnly)
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);

        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);
        return response.StatusCode;
    }
}