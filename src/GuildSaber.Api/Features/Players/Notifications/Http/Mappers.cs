using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Players;

namespace GuildSaber.Api.Features.Players.Notifications.Http;

public static class NotificationMappers
{
    public static Expression<Func<PlayerNotification, NotificationResponses.PlayerNotification>>
        MapNotificationExpression
        => notification => new NotificationResponses.PlayerNotification(
            notification.Id,
            notification.CreatedAt,
            notification.GuildId,
            notification.Guild.Info.Name,
            notification.Kind,
            notification.Reason,
            notification.Read);

    public static IQueryable<NotificationResponses.GuildNotificationSummary> SummarizeByGuild(
        this IQueryable<PlayerNotification> notifications)
        => notifications.GroupBy(x => new { x.GuildId, x.Guild.Info.Name })
            .OrderByDescending(group => group.Max(x => x.Id))
            .Select(group => new NotificationResponses.GuildNotificationSummary(
                group.Key.GuildId, group.Key.Name, group.Count(x => !x.Read), group.Max(x => x.Id)));
}