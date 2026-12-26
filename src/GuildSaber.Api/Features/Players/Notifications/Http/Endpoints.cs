using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Players.Notifications.Http.NotificationRequests;
using static GuildSaber.Api.Features.Players.Notifications.Http.NotificationResponses;
using ServerNotification = GuildSaber.Database.Models.Server.Players.PlayerNotification;

namespace GuildSaber.Api.Features.Players.Notifications.Http;

public sealed class NotificationEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("players/@me/notifications")
            .WithTag("Players.Notifications", description: "Private notifications for the current player.")
            .RequireAuthorization();

        group.MapGet("/", GetNotificationsAsync)
            .WithNoStore()
            .WithName("GetNotifications")
            .WithSummary("Get the current player's notifications, newest first.")
            .WithDescription("Use nextBeforeId as the next page's beforeId with the same filters.");

        group.MapGet("/summary", GetNotificationSummaryAsync)
            .WithPlayerReadQueue()
            .WithNoStore()
            .WithName("GetNotificationSummary")
            .WithSummary("Get unread counts and the latest notification ID for the inbox and each guild.");

        group.MapPut("/{notificationId}/read", SetNotificationReadAsync)
            .WithNoStore()
            .WithName("SetNotificationRead")
            .WithSummary("Mark one notification as read or unread.");

        group.MapPut("/read", MarkNotificationsReadAsync)
            .WithNoStore()
            .WithName("MarkNotificationsRead")
            .WithSummary("Mark notifications as read through the last seen ID.")
            .WithDescription("Returns 404 if the ID does not belong to the current player and selected guild.");
    }

    private static IQueryable<ServerNotification> Inbox(
        ServerDbContext dbContext, PlayerId playerId, GuildId? guildId = null)
    {
        var query = dbContext.PlayerNotifications.Where(x => x.PlayerId == playerId);
        return guildId is { } id ? query.Where(x => x.GuildId == id) : query;
    }

    private static async Task<Ok<NotificationPage>> GetNotificationsAsync(
        ClaimsPrincipal principal, ServerDbContext dbContext, [AsParameters] Filters filters,
        [Range(1, 100)] int pageSize = 20, CancellationToken token = default)
    {
        var playerId = principal.GetPlayerId()!.Value;
        var query = Inbox(dbContext, playerId, filters.GuildId);
        if (filters.UnreadOnly)
            query = query.Where(x => !x.Read);
        if (filters.BeforeId is { } beforeId)
            query = query.Where(x => x.Id < beforeId);

        var items = await query.OrderByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(NotificationMappers.MapNotificationExpression)
            .ToArrayAsync(token);
        return TypedResults.Ok(items.Length > pageSize
            ? new NotificationPage(playerId, items[..pageSize], items[pageSize - 1].Id)
            : new NotificationPage(playerId, items, null));
    }

    private static async Task<Ok<NotificationSummary>> GetNotificationSummaryAsync(
        ClaimsPrincipal principal, ServerDbContext dbContext, CancellationToken token)
    {
        var playerId = principal.GetPlayerId()!.Value;
        var guilds = await Inbox(dbContext, playerId).SummarizeByGuild().ToArrayAsync(token);
        return TypedResults.Ok(new NotificationSummary(
            playerId, guilds.Sum(x => x.UnreadCount), guilds.FirstOrDefault()?.LatestId, guilds));
    }

    private static async Task<Results<NoContent, NotFound>> SetNotificationReadAsync(
        NotificationId notificationId, SetNotificationRead request, ClaimsPrincipal principal,
        ServerDbContext dbContext, CancellationToken token)
        => await Inbox(dbContext, principal.GetPlayerId()!.Value)
            .Where(x => x.Id == notificationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Read, request.Read), token) == 0
            ? TypedResults.NotFound()
            : TypedResults.NoContent();

    private static async Task<Results<NoContent, NotFound>> MarkNotificationsReadAsync(
        MarkNotificationsRead request, ClaimsPrincipal principal, ServerDbContext dbContext, CancellationToken token)
    {
        var query = Inbox(dbContext, principal.GetPlayerId()!.Value, request.GuildId);
        if (!await query.AnyAsync(x => x.Id == request.ThroughId, token))
            return TypedResults.NotFound();

        await query.Where(x => !x.Read && x.Id <= request.ThroughId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Read, true), token);

        return TypedResults.NoContent();
    }
}