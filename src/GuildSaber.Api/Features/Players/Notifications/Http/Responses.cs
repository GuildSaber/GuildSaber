using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Players.Notifications.Http;

public static class NotificationResponses
{
    public sealed record PlayerNotification(
        NotificationId Id,
        DateTimeOffset CreatedAt,
        GuildId GuildId,
        string GuildName,
        NotificationKind Kind,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Reason,
        bool Read);

    /// <param name="PlayerId">Authenticated recipient of this page.</param>
    /// <param name="Data">Notifications ordered by descending ID.</param>
    /// <param name="NextBeforeId">Pass this ID as beforeId to fetch older messages. Null on the last page.</param>
    public sealed record NotificationPage(
        PlayerId PlayerId,
        PlayerNotification[] Data,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] NotificationId? NextBeforeId);

    public sealed record GuildNotificationSummary(
        GuildId GuildId,
        string GuildName,
        int UnreadCount,
        NotificationId LatestId);

    /// <param name="PlayerId">Authenticated owner of this inbox.</param>
    /// <param name="UnreadCount">Number of unread messages across all guilds.</param>
    /// <param name="LatestId">Newest notification ID, including read messages. Null for an empty inbox.</param>
    /// <param name="Guilds">Guilds represented in the inbox, even if the player is not a member.</param>
    public sealed record NotificationSummary(
        PlayerId PlayerId,
        int UnreadCount,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] NotificationId? LatestId,
        GuildNotificationSummary[] Guilds);
}