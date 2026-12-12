using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Shared;
using GuildSaber.CSharpClient.Models;
using static GuildSaber.Api.Features.Guilds.Contexts.Categories.Http.CategoryResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds.Contexts.Categories;

/// <summary>
/// Client for interacting with category endpoints.
/// </summary>
public sealed class CategoryClient(
    HttpClient httpClient,
    Uri cdnBaseUri,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    private static Uri GetCategoriesUrl(int page, int pageSize)
        => new($"categories?page={page}&pageSize={pageSize}", UriKind.Relative);

    /// <summary>
    /// Gets a paginated list of all categories.
    /// </summary>
    /// <param name="page">The page number (1-based).</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing a paginated list of categories.</returns>
    public async Task<Result<PagedList<Category>>> GetAsync(
        int page = 1, int pageSize = 10, CancellationToken token = default)
        => await httpClient.GetAsync(GetCategoriesUrl(page, pageSize), token).ConfigureAwait(false) switch
        {
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<PagedList<Category>>(
                    $"Failed to retrieve categories at page {page}: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                    .ReadFromJsonAsync<PagedList<Category>>(jsonOptions, cancellationToken: token), token)
                .ConfigureAwait(false)
        };

    /// <summary>
    /// Gets a category by its ID.
    /// </summary>
    /// <param name="categoryId">The ID of the category to retrieve.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the category if found, or null if not found.</returns>
    public async Task<Result<Category?>> GetByIdAsync(CategoryId categoryId, CancellationToken token = default)
        => await httpClient.GetAsync($"categories/{categoryId}", token).ConfigureAwait(false) switch
        {
            { StatusCode: HttpStatusCode.NotFound } => Success<Category?>(null),
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<Category?>(
                    $"Failed to retrieve category with ID {categoryId}: {(int)statusCode} ({reasonPhrase})"),
            var response => await TryAsync(() => response.Content
                .ReadFromJsonAsync<Category?>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false)
        };

    /// <summary>
    /// Gets all categories for a specific guild.
    /// </summary>
    /// <param name="guildId">The ID of the guild to retrieve categories for.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing an array of categories for the specified guild.</returns>
    public async Task<Result<Category[]>> GetAllByGuildIdAsync(GuildId guildId, CancellationToken token = default)
        => await httpClient.GetAsync($"guilds/{guildId}/categories", token).ConfigureAwait(false) switch
        {
            { IsSuccessStatusCode: false, StatusCode: var statusCode, ReasonPhrase: var reasonPhrase }
                => Failure<Category[]>(
                    $"Failed to retrieve categories for guild with ID {guildId}: {(int)statusCode} ({reasonPhrase})"),
            var response => (await TryAsync(() => response.Content
                .ReadFromJsonAsync<Category[]>(jsonOptions, cancellationToken: token), token).ConfigureAwait(false))!
        };

    public async Task<Result<Category[]>> GetAllByContextIdAsync(
        ContextId contextId, CancellationToken token = default)
    {
        using var response = await httpClient.GetAsync($"contexts/{contextId}/categories", token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Failure<Category[]>(
                $"Failed to retrieve categories for context {contextId}: {(int)response.StatusCode} ({response.ReasonPhrase})");

        var content = response.Content;
        return (await TryAsync(() => content.ReadFromJsonAsync<Category[]>(jsonOptions, token), token)
            .ConfigureAwait(false))!;
    }

    /// <summary>
    /// Creates a new category in a context.
    /// </summary>
    /// <param name="contextId">The context that owns the category.</param>
    /// <param name="request">The category creation request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the created category.</returns>
    public Task<Result<Category>> CreateAsync(
        ContextId contextId, CategoryRequests.CreateCategory request, CancellationToken token = default)
        => SaveAsync(HttpMethod.Post, $"contexts/{contextId}/categories", request, token);

    /// <summary>
    /// Updates an existing category in a context.
    /// </summary>
    /// <param name="contextId">The context that owns the category.</param>
    /// <param name="categoryId">The ID of the category to update.</param>
    /// <param name="request">The category update request.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result containing the updated category.</returns>
    public Task<Result<Category>> UpdateAsync(
        ContextId contextId, CategoryId categoryId, CategoryRequests.UpdateCategory request,
        CancellationToken token = default)
        => SaveAsync(HttpMethod.Put, $"contexts/{contextId}/categories/{categoryId}", request, token);

    private async Task<Result<Category>> SaveAsync<T>(
        HttpMethod method, string path, T request, CancellationToken token)
    {
        using var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = authenticationHeader;
        message.Content = JsonContent.Create(request, options: jsonOptions);
        using var response = await httpClient.SendAsync(message, token).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return Failure<Category>("This category or its context no longer exists.");

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
        {
            var problem = await TryAsync(() => response.Content.ReadFromJsonAsync<ProblemDetails>(jsonOptions, token),
                token).ConfigureAwait(false);
            if (problem.GetValueOrDefault()?.GetMessage() is { } error)
                return Failure<Category>(error);
        }

        if (!response.IsSuccessStatusCode)
            return Failure<Category>($"Failed to save category: {(int)response.StatusCode} ({response.ReasonPhrase})");

        var content = response.Content;
        return await TryAsync(() => content.ReadFromJsonAsync<Category>(jsonOptions, token), token)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes a category from a context.
    /// </summary>
    /// <remarks>
    /// Removes category associations and member stats. Deletion fails if an achievement uses the category.
    /// Proposal history retains its category and achievement snapshots.
    /// </remarks>
    /// <param name="contextId">The context that owns the category.</param>
    /// <param name="categoryId">The ID of the category to delete.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result indicating success (true) or not found (false).</returns>
    public async Task<Result<bool>> DeleteAsync(
        ContextId contextId, CategoryId categoryId, CancellationToken token = default)
        => (await DeleteWithConflictAsync(contextId, categoryId, token).ConfigureAwait(false))
            .Match(Success, static error => Failure<bool>(error.Message));

    /// <summary>Deletes a category and reports map pools, XP thresholds, and completion rewards that use it.</summary>
    public async Task<Result<bool, AchievementDeletionError>> DeleteWithConflictAsync(
        ContextId contextId, CategoryId categoryId, CancellationToken token = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, $"contexts/{contextId}/categories/{categoryId}");
        message.Headers.Authorization = authenticationHeader;
        using var response = await httpClient.SendAsync(message, token).ConfigureAwait(false);
        return await AchievementDeletionClient.ReadAsync(response, jsonOptions,
            $"category {categoryId} in context {contextId}", token).ConfigureAwait(false);
    }

    /// <summary>
    /// Replaces the logo of a category with a square static PNG image up to 2 MiB and 1024 pixels per side.
    /// </summary>
    /// <param name="contextId">The context that owns the category.</param>
    /// <param name="categoryId">The ID of the category to update.</param>
    /// <param name="png">The PNG image stream. The request disposes the stream after sending it.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A result indicating whether the logo was uploaded.</returns>
    public Task<Result> UploadLogoAsync(
        ContextId contextId, CategoryId categoryId, Stream png, CancellationToken token = default)
        => httpClient.UploadImageAsync($"contexts/{contextId}/categories/{categoryId}/logo", png, "logo.png",
            "image/png",
            authenticationHeader, jsonOptions, "category logo",
            $"Category {categoryId} not found in context {contextId}.", token);

    public Uri GetLogoUrl(int id) => new(cdnBaseUri, $"categories/{id}/logo.png");
}