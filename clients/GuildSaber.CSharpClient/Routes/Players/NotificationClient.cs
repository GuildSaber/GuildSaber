using System.Net.Http.Headers;
using System.Text.Json;
using CSharpFunctionalExtensions;
using static GuildSaber.Api.Features.Players.Notifications.Http.NotificationRequests;
using static GuildSaber.Api.Features.Players.Notifications.Http.NotificationResponses;

namespace GuildSaber.CSharpClient.Routes.Players;

/// <summary>Private notifications for the authenticated player.</summary>
public sealed class NotificationClient(
    HttpClient httpClient,
    AuthenticationHeaderValue? authenticationHeader,
    JsonSerializerOptions jsonOptions)
{
    private const string Inbox = "players/@me/notifications";

    /// <summary>Gets the newest matching notifications before the supplied cursor.</summary>
    public Task<Result<NotificationPage>> GetAsync(
        Filters filters = default, int pageSize = 20, CancellationToken token = default)
    {
        var path = $"{Inbox}?pageSize={pageSize}";
        if (filters.GuildId is { } guildId) path += $"&guildId={guildId}";
        if (filters.UnreadOnly) path += "&unreadOnly=true";
        if (filters.BeforeId is { } beforeId) path += $"&beforeId={beforeId}";
        return GetAsync<NotificationPage>(path, token);
    }

    /// <summary>Gets unread counts and the latest notification ID across guilds.</summary>
    public Task<Result<NotificationSummary>> GetSummaryAsync(CancellationToken token = default)
        => GetAsync<NotificationSummary>($"{Inbox}/summary", token);

    /// <summary>Marks one notification as read or unread.</summary>
    public Task<Result> SetReadAsync(NotificationId notificationId, bool read, CancellationToken token = default)
        => PutAsync($"{Inbox}/{notificationId}/read", new SetNotificationRead(read), token);

    /// <summary>Marks messages through the given inbox or guild notification ID as read.</summary>
    public Task<Result> MarkReadAsync(
        NotificationId throughId, GuildId? guildId = null, CancellationToken token = default)
        => PutAsync($"{Inbox}/read", new MarkNotificationsRead(throughId, guildId), token);

    private async Task<Result<T>> GetAsync<T>(string path, CancellationToken token) where T : class
    {
        using var response = await httpClient.GetAsync(new Uri(path, UriKind.Relative), authenticationHeader, token)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return Failure<T>($"GET {path} failed: {(int)response.StatusCode} ({response.ReasonPhrase})");

        return await TryAsync(async () =>
            await response.Content.ReadFromJsonAsync<T>(jsonOptions, token).ConfigureAwait(false)
            ?? throw new JsonException("Missing notification response."), token).ConfigureAwait(false);
    }

    private async Task<Result> PutAsync<T>(string path, T body, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Authorization = authenticationHeader;
        request.Content = JsonContent.Create(body, options: jsonOptions);
        using var response = await httpClient.SendAsync(request, token).ConfigureAwait(false);
        return response.IsSuccessStatusCode
            ? Success()
            : Failure($"PUT {path} failed: {(int)response.StatusCode} ({response.ReasonPhrase})");
    }
}