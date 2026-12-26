using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Api.Features.Guilds.Points.Http;
using GuildSaber.Api.Shared;
using GuildSaber.CSharpClient.Models;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds;

/// <summary>
/// Client for interacting with guild endpoints.
/// </summary>
public sealed class GuildClient(
    HttpClient httpClient,
    Uri cdnBaseUri,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    public sealed record ContextDeletionError(int Status, string Detail, ContextDeletionConflict? Conflict = null);

    private static Uri GetGuildsUrl(string? search, PaginatedRequestOptions<GuildRequests.EGuildSorter> options)
    {
        var url =
            $"guilds?page={options.Page}&pageSize={options.PageSize}&order={options.Order}&sortBy={options.SortBy}";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search)}";
        return new Uri(url, UriKind.Relative);
    }

    /// <summary>
    /// Gets a guild by its ID.
    /// </summary>
    /// <param name="guildId">The ID of the guild to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the guild if found, or null if not found.</returns>
    public async Task<Result<Guild?>> GetByIdAsync(GuildId guildId, CancellationToken token = default)
        => await httpClient.GetAsync($"guilds/{guildId}", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<Guild?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<Guild?>(
                    $"Failed to retrieve guild with ID {guildId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<Guild>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>Replaces admission rules if they still match the guild leader's original selection.</summary>
    public Task<Result> SetAdmissionAsync(
        GuildId guildId, GuildRequests.SetGuildAdmission request, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Put, $"guilds/{guildId}/admission",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>
    /// Gets extended guild information by its ID.
    /// </summary>
    /// <param name="guildId">The ID of the guild to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the extended guild info if found, or null if not found.</returns>
    public async Task<Result<GuildExtended?>> GetExtendedByIdAsync(GuildId guildId, CancellationToken token = default)
        => await httpClient.GetAsync($"guilds/{guildId}/extended", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<GuildExtended?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<GuildExtended?>(
                    $"Failed to retrieve guild with ID {guildId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<GuildExtended>(jsonOptions, cancellationToken: token), token)
                .ConfigureAwait(false)
        };

    /// <summary>Gets each distinct guild in first-seen order, with a null entry for a missing guild.</summary>
    public Task<Result<IEnumerable<GuildExtended?>>> GetExtendedByIdsAsync(
        IEnumerable<GuildId> guildIds, CancellationToken token = default)
        => RequestBatch.GetAsync(guildIds.Distinct(), GetExtendedByIdAsync, token);

    /// <summary>
    /// Gets a guild by its Discord guild ID.
    /// </summary>
    /// <param name="discordGuildId">The Discord guild ID to search for.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the guild if found, or null if not found.</returns>
    public async Task<Result<Guild?>> GetByDiscordIdAsync(
        DiscordGuildId discordGuildId, CancellationToken token = default)
        => await httpClient.GetAsync($"guilds/by-discord-id/{discordGuildId}", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<Guild?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<Guild?>(
                    $"Failed to retrieve guild with Discord ID {discordGuildId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<Guild>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>
    /// Looks up a guild's ID by its Discord guild ID.
    /// </summary>
    /// <param name="discordGuildId">The Discord guild ID to look up.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the guild ID if found, or null if not found.</returns>
    public async Task<Result<GuildId?>> LookupGuildIdByDiscordGuildIdAsync(
        DiscordGuildId discordGuildId, CancellationToken token = default)
        => await httpClient.GetAsync($"guilds/lookup/discord/{discordGuildId}", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<GuildId?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<GuildId?>(
                    $"Failed to lookup guild by Discord ID {discordGuildId}, status code: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<GuildId?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>
    /// Gets a paginated list of guilds with optional search filtering.
    /// </summary>
    /// <param name="search">Optional search term to filter guilds by name.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing a paginated list of guilds.</returns>
    public async Task<Result<PagedList<Guild>>> GetAsync(
        string? search, PaginatedRequestOptions<GuildRequests.EGuildSorter> requestOptions,
        CancellationToken token = default)
        => await httpClient.GetAsync(GetGuildsUrl(search, requestOptions), token).ConfigureAwait(false) switch
        {
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<PagedList<Guild>>(
                    $"Failed to retrieve guilds at page {requestOptions.Page}: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<PagedList<Guild>>(jsonOptions, cancellationToken: token), token)
                .ConfigureAwait(false)
        };

    /// <summary>
    /// Asynchronously retrieves guilds with customizable pagination, sorting, and ordering.
    /// </summary>
    /// <param name="search">Optional search term to filter guilds by name.</param>
    /// <param name="requestOptions">Pagination, sorting, and ordering settings for the request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>
    /// An async enumerable sequence of <see cref="Result{T}" /> containing nullable arrays of
    /// <see cref="Guild" />.
    /// </returns>
    /// <remarks>
    /// Each successful result contains:
    /// - A page of guilds when data is available
    /// - An empty array when no more data is available (HTTP 2XX)
    /// Enumeration stops automatically after receiving null, an empty array, or an error.
    /// </remarks>
    public async IAsyncEnumerable<Result<Guild[]>> GetAsyncEnumerable(
        string? search,
        PaginatedRequestOptions<GuildRequests.EGuildSorter> requestOptions,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        while (requestOptions.Page <= requestOptions.MaxPage)
        {
            var url = GetGuildsUrl(search, requestOptions);
            var response = await httpClient.GetAsync(url, token).ConfigureAwait(false);
            requestOptions.Page++;

            Result<Guild[]> result;
            yield return result = response switch
            {
                { IsSuccessStatusCode: false } => Failure<Guild[]>(
                    $"Failed to retrieve guilds at page {requestOptions.Page - 1}" +
                    $": {response.StatusCode} {response.ReasonPhrase}"),
                _ => await TryAsync(() => response.Content
                        .ReadFromJsonAsync<PagedList<Guild>>(jsonOptions, token), token)
                    .Map(Guild[] (parsed) => parsed.Data)
                    .ConfigureAwait(false)
            };

            if (result is { IsFailure: true } or { Value: null or [] })
                yield break;
        }
    }

    /// <summary>
    /// Sets or removes the Discord guild ID for a guild.
    /// </summary>
    /// <param name="guildId">The ID of the guild to update.</param>
    /// <param name="discordGuildId">The Discord guild ID to set, or null to remove.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the updated guild.</returns>
    public async Task<Result<Guild>> SetDiscordGuildIdAsync(
        GuildId guildId, ulong? discordGuildId, CancellationToken token = default)
    {
        var request = new HttpRequestMessage(new HttpMethod("PATCH"), $"guilds/{guildId}")
        {
            Headers = { Authorization = authenticationHeader },
            Content = new StringContent(
                $$"""
                  [{"op":
                      "{{(discordGuildId is null ? "remove" : "replace")}}",
                      "path":"/{{nameof(Guild.DiscordInfo)}}/{{nameof(GuildDiscordInfo.MainDiscordGuildId)}}",
                      "value":"{{discordGuildId}}"
                  }]
                  """, Encoding.UTF8, "application/json-patch+json"
            )
        };

        var response = await httpClient.SendAsync(request, token)
            .ConfigureAwait(false);

        return response switch
        {
            { StatusCode: HttpStatusCode.NotFound }
                => Failure<Guild>($"Guild with ID {guildId} not found."),
            { StatusCode: HttpStatusCode.Unauthorized }
                => Failure<Guild>(
                    $"You are not authorized to modify the Discord guild ID for guild {guildId}. " +
                    "This action requires either manager privileges or the GuildLeader role in this guild."),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<Guild>(
                    $"Failed to update guild {guildId}, status code: {(int)statusCode} ({reasonPhrase})"),
            _ => await TryAsync(async () =>
            {
                var guild = await response.Content.ReadFromJsonAsync<Guild>(jsonOptions, cancellationToken: token)
                    .ConfigureAwait(false);
                return guild!;
            }, token).ConfigureAwait(false)
        };
    }

    /// <summary>Gets a point and its attached contexts, or null if it does not belong to this guild.</summary>
    public async Task<Result<PointResponses.Point?>> GetPointAsync(
        GuildId guildId, PointId pointId, CancellationToken token = default)
    {
        using var response = await httpClient.GetAsync($"guilds/{guildId}/points/{pointId}", token)
            .ConfigureAwait(false);

        return response.StatusCode == HttpStatusCode.NotFound
            ? Success<PointResponses.Point?>(null)
            : await ReadGuildAsync<PointResponses.Point?>(response, token).ConfigureAwait(false);
    }

    /// <summary>Creates a guild point and queues scoring for the selected contexts.</summary>
    public Task<Result<PointResponses.Point>> CreatePointAsync(
        GuildId guildId, PointRequests.CreatePoint request, CancellationToken token = default)
        => SendGuildAsync<PointResponses.Point>(HttpMethod.Post, $"guilds/{guildId}/points",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Attaches a guild point to a context. An existing attachment succeeds without another refresh.</summary>
    public Task<Result> AttachPointAsync(
        GuildId guildId, PointId pointId, ContextId contextId, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Put, $"guilds/{guildId}/points/{pointId}/contexts/{contextId}", null, token);

    /// <summary>Gets a context in a guild, or null if the context was not found there.</summary>
    public async Task<Result<GuildContext?>> GetContextAsync(
        GuildId guildId, ContextId contextId, CancellationToken token = default)
    {
        using var response = await httpClient.GetAsync($"guilds/{guildId}/contexts/{contextId}", token)
            .ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? Success<GuildContext?>(null)
            : await ReadGuildAsync<GuildContext?>(response, token).ConfigureAwait(false);
    }

    /// <summary>Gets the guild's current context count and maximum, including boosts.</summary>
    public Task<Result<ContextLimit>> GetContextLimitAsync(GuildId guildId, CancellationToken token = default)
        => SendGuildAsync<ContextLimit>(HttpMethod.Get, $"guilds/{guildId}/context-limit", null, token);

    /// <summary>Creates a context with the default context's members and points, ready for independent rankings.</summary>
    public Task<Result<GuildContext>> CreateContextAsync(
        GuildId guildId, GuildRequests.CreateContext request, CancellationToken token = default)
        => SendGuildAsync<GuildContext>(HttpMethod.Post, $"guilds/{guildId}/contexts",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Replaces the context's name and description without changing its rankings or sync settings.</summary>
    public Task<Result> UpdateContextAsync(
        GuildId guildId, ContextId contextId, GuildRequests.UpdateContext request, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Put, $"guilds/{guildId}/contexts/{contextId}",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Gets the current name, blockers and data affected by deleting a context.</summary>
    public Task<Result<ContextDeletionPreview>> GetContextDeletionPreviewAsync(
        GuildId guildId, ContextId contextId, CancellationToken token = default)
        => SendGuildAsync<ContextDeletionPreview>(HttpMethod.Get,
            $"guilds/{guildId}/contexts/{contextId}/deletion-preview", null, token);

    /// <summary>Permanently deletes a non-default context after the leader confirms its exact name.</summary>
    public async Task<UnitResult<ContextDeletionError>> DeleteContextAsync(
        GuildId guildId, ContextId contextId, string confirmName, CancellationToken token = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete,
            $"guilds/{guildId}/contexts/{contextId}?confirmName={Uri.EscapeDataString(confirmName)}");

        request.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);

        if (response.IsSuccessStatusCode) return UnitResult.Success<ContextDeletionError>();

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var conflict = await TryAsync(() => response.Content.ReadFromJsonAsync<ContextDeletionConflict>(
                jsonOptions, token), token).ConfigureAwait(false);

            if (conflict.GetValueOrDefault() is { } problem)
                return Failure(new ContextDeletionError(problem.Status, problem.Detail, problem));
        }

        return Failure(new ContextDeletionError((int)response.StatusCode,
            await ReadGuildErrorAsync(response, token).ConfigureAwait(false)));
    }

    /// <summary>Gets the guild's source and target contexts, or null when sync is disabled.</summary>
    public async Task<Result<ContextSync?>> GetContextSyncAsync(GuildId guildId, CancellationToken token = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"guilds/{guildId}/context-sync");
        request.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NoContent
            ? Success<ContextSync?>(null)
            : await ReadGuildAsync<ContextSync?>(response, token).ConfigureAwait(false);
    }

    /// <summary>Syncs categories and ranked maps from the source to the target, keeping achievements separate.</summary>
    public Task<Result> SetContextSyncAsync(
        GuildId guildId, GuildRequests.SetContextSync request, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Put, $"guilds/{guildId}/context-sync",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Stops syncing and leaves the target's categories and ranked maps in place.</summary>
    public Task<Result> DisableContextSyncAsync(
        GuildId guildId, ContextId sourceContextId, ContextId targetContextId, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Delete,
            $"guilds/{guildId}/context-sync?sourceContextId={sourceContextId}&targetContextId={targetContextId}", null,
            token);

    /// <summary>Clears a context's ranked maps and categories while retaining achievements and request history.</summary>
    public Task<Result> ClearContextRankingsAsync(
        GuildId guildId, ContextId contextId, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Delete, $"guilds/{guildId}/contexts/{contextId}/rankings", null, token);

    /// <summary>Lists active guild members, optionally filtered by name, player ID or staff membership.</summary>
    public Task<Result<PagedList<MemberResponses.Member>>> GetMembersAsync(
        GuildId guildId, MemberRequests.Filters filters, PaginatedRequestOptions<MemberRequests.EMemberSorters> options,
        CancellationToken token = default)
        => GetMemberPageAsync<MemberResponses.Member, MemberRequests.EMemberSorters>(
            $"guilds/{guildId}/members", filters.Search, options, filters.StaffOnly, token);

    /// <summary>Lists banned players for a guild leader.</summary>
    public Task<Result<PagedList<MemberResponses.Member>>> GetBansAsync(
        GuildId guildId, MemberRequests.BanFilters filters,
        PaginatedRequestOptions<MemberRequests.EMemberSorters> options,
        CancellationToken token = default)
        => GetMemberPageAsync<MemberResponses.Member, MemberRequests.EMemberSorters>(
            $"guilds/{guildId}/bans", filters.Search, options, token: token);

    /// <summary>Lists moderation history for a guild leader, filtered by player or moderator.</summary>
    public Task<Result<PagedList<MemberResponses.ModerationEntry>>> GetModerationHistoryAsync(
        GuildId guildId, MemberRequests.HistoryFilters filters,
        PaginatedRequestOptions<MemberRequests.EHistorySorters> options, CancellationToken token = default)
        => GetMemberPageAsync<MemberResponses.ModerationEntry, MemberRequests.EHistorySorters>(
            $"guilds/{guildId}/moderation-history", filters.Search, options, token: token);

    private async Task<Result<PagedList<T>>> GetMemberPageAsync<T, TSort>(
        string path, string? search, PaginatedRequestOptions<TSort> options, bool staffOnly = false,
        CancellationToken token = default) where TSort : struct, Enum
    {
        var url =
            $"{path}?page={options.Page}&pageSize={options.PageSize}&sortBy={options.SortBy}&order={options.Order}";
        if (staffOnly) url += "&staffOnly=true";
        if (!string.IsNullOrWhiteSpace(search))
            url += $"&search={Uri.EscapeDataString(search)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);
        return await ReadGuildAsync<PagedList<T>>(response, token).ConfigureAwait(false);
    }

    /// <summary>Leaves the guild or withdraws the signed-in player's pending application.</summary>
    public Task<Result> DepartGuildAtMeAsync(
        GuildId guildId, MemberRequests.DepartGuild request, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Post, $"guilds/{guildId}/members/departure",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Replaces team roles if the roles and membership edit time still match the leader's selection.</summary>
    public Task<Result> SetMemberRolesAsync(
        GuildId guildId, PlayerId playerId, MemberRequests.SetMemberRoles request, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Put, $"guilds/{guildId}/members/{playerId}/roles",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Moderates the selected membership or pending application as a guild leader.</summary>
    public Task<Result> ModerateMemberAsync(
        GuildId guildId, PlayerId playerId, MemberRequests.ModerateMember request, CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Post, $"guilds/{guildId}/members/{playerId}/moderation",
            JsonContent.Create(request, options: jsonOptions), token);

    /// <summary>Lists pending guild applications, oldest first, for the guild's reviewers.</summary>
    public async Task<Result<PagedList<MemberResponses.GuildApplication>>> GetApplicationsAsync(
        GuildId guildId, int page = 1, int pageSize = 10, CancellationToken token = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"guilds/{guildId}/applications?page={page}&pageSize={pageSize}");
        request.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);
        return await ReadGuildAsync<PagedList<MemberResponses.GuildApplication>>(response, token).ConfigureAwait(false);
    }

    /// <summary>Accepts or refuses a single application. A later application has a different ID.</summary>
    public Task<Result> ReviewApplicationAsync(
        GuildId guildId, GuildApplicationId applicationId, MemberRequests.ReviewGuildApplication request,
        CancellationToken token = default)
        => SendGuildChangeAsync(HttpMethod.Post, $"guilds/{guildId}/applications/{applicationId}/review",
            JsonContent.Create(request, options: jsonOptions), token);

    private async Task<Result<T>> ReadGuildAsync<T>(HttpResponseMessage response, CancellationToken token)
    {
        if (!response.IsSuccessStatusCode)
            return Failure<T>(await ReadGuildErrorAsync(response, token).ConfigureAwait(false));

        var result = await TryAsync(() => response.Content.ReadFromJsonAsync<T>(jsonOptions, token), token)
            .ConfigureAwait(false);
        if (!result.TryGetValue(out var value, out var error))
            return Failure<T>(error);

        return value is null ? Failure<T>("The API returned no guild data.") : Success(value);
    }

    private async Task<Result<T>> SendGuildAsync<T>(
        HttpMethod method, string path, HttpContent? content, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Headers = { Authorization = authenticationHeader },
            Content = content
        };
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);

        return await ReadGuildAsync<T>(response, token).ConfigureAwait(false);
    }

    private async Task<Result> SendGuildChangeAsync(
        HttpMethod method, string path, HttpContent? content, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = authenticationHeader;
        request.Content = content;
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? Success()
            : Failure(await ReadGuildErrorAsync(response, token).ConfigureAwait(false));
    }

    private async Task<string> ReadGuildErrorAsync(HttpResponseMessage response, CancellationToken token)
        => (await TryAsync(() => response.Content.ReadFromJsonAsync<ProblemDetails>(jsonOptions, token), token)
               .ConfigureAwait(false)).GetValueOrDefault()?.GetMessage()
           ?? $"Guild request failed ({(int)response.StatusCode} {response.ReasonPhrase}).";

    /// <summary>Replaces the guild logo with a square JPEG image up to 2 MiB and 2048 pixels per side.</summary>
    /// <param name="guildId">The ID of the guild.</param>
    /// <param name="jpeg">The JPEG image stream. The request disposes the stream after sending it.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result indicating whether the logo was uploaded.</returns>
    public Task<Result> UploadLogoAsync(GuildId guildId, Stream jpeg, CancellationToken token = default)
        => httpClient.UploadImageAsync($"guilds/{guildId}/logo", jpeg, "logo.jpg", "image/jpeg",
            authenticationHeader, jsonOptions, "guild logo", $"Guild with ID {guildId} not found.", token);

    /// <summary>Replaces the guild banner with a 15:2 JPEG image up to 2 MiB and 2048 pixels per side.</summary>
    /// <param name="guildId">The ID of the guild.</param>
    /// <param name="jpeg">The JPEG image stream. The request disposes the stream after sending it.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result indicating whether the banner was uploaded.</returns>
    public Task<Result> UploadBannerAsync(GuildId guildId, Stream jpeg, CancellationToken token = default)
        => httpClient.UploadImageAsync($"guilds/{guildId}/banner", jpeg, "banner.jpg", "image/jpeg",
            authenticationHeader, jsonOptions, "guild banner", $"Guild with ID {guildId} not found.", token);

    public Uri GetLogoUrl(GuildId id) => new(cdnBaseUri, $"guilds/{id}/logo.jpg");
    public Uri GetGuildBannerUrl(GuildId id) => new(cdnBaseUri, $"guilds/{id}/banner.jpg");
}