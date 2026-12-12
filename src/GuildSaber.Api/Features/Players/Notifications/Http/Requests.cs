using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Players.Notifications.Http;

public static class NotificationRequests
{
    /// <param name="GuildId">Limit the inbox to one guild. Omit for all guilds.</param>
    /// <param name="UnreadOnly">Return only unread notifications. Defaults to false.</param>
    /// <param name="BeforeId">Exclusive cursor from the previous page. Omit to start with the newest message.</param>
    public readonly record struct Filters(
        [property: FromQuery(Name = "guildId")] GuildId? GuildId = null,
        [property: FromQuery(Name = "unreadOnly")] bool UnreadOnly = false,
        [property: FromQuery(Name = "beforeId")] NotificationId? BeforeId = null);

    /// <param name="Read">True to mark the notification as read, false to mark it as unread.</param>
    public sealed record SetNotificationRead([property: JsonRequired] bool Read);

    /// <param name="ThroughId">Last seen notification ID, inclusive. Newer messages stay unread.</param>
    /// <param name="GuildId">Limit the update to this guild and use its latest ID. Omit for the entire inbox.</param>
    public sealed record MarkNotificationsRead(
        [property: JsonRequired] NotificationId ThroughId,
        GuildId? GuildId = null);
}