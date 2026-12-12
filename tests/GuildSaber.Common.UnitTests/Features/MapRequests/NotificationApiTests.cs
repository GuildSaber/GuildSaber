extern alias Client;
using System.Drawing;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Players;
using Microsoft.EntityFrameworkCore;
using Filters = Client::GuildSaber.Api.Features.Players.Notifications.Http.NotificationRequests.Filters;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private const string InboxUrl = "players/@me/notifications";

    [Test]
    public async Task Notifications_ShouldRequireAuthenticationAndKeepRefusalReasonsPrivate()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var inbox = client.Notifications;
            var first = new PlayerId(1);
            var applicant = new PlayerId(2);
            var accepted = PlayerNotification.GuildApplicationAccepted(first, _guild, _createdAt);
            var refused = PlayerNotification.GuildApplicationRefused(
                applicant, _guild, _transitionAt, "Try again later");
            database.Context.PlayerNotifications.Add(accepted);
            await database.Context.SaveChangesAsync();
            database.Context.PlayerNotifications.Add(refused);
            await database.Context.SaveChangesAsync();

            var readUrl = $"{InboxUrl}/{refused.Id}/read";
            var bulk = new { throughId = refused.Id };
            (await http.GetAsync(InboxUrl)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await http.GetAsync($"{InboxUrl}/summary")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await http.PutAsJsonAsync(readUrl, new { read = true })).StatusCode.Should()
                .Be(HttpStatusCode.Unauthorized);
            (await http.PutAsJsonAsync($"{InboxUrl}/read", bulk)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            http.DefaultRequestHeaders.Add("X-Test-Player", first.ToString());
            foreach (var path in new[] { InboxUrl, $"{InboxUrl}/summary" })
            {
                using var response = await http.GetAsync($"{path}?playerId={applicant}");
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                response.Headers.CacheControl!.Private.Should().BeTrue();
                response.Headers.CacheControl.NoStore.Should().BeTrue();
                (await response.Content.ReadAsStringAsync()).Should().NotContain(refused.Reason!);
            }

            var own = (await inbox.GetAsync()).Value;
            own.PlayerId.Should().Be(first);
            var receipt = own.Data.Single();
            receipt.Id.Should().Be(accepted.Id);
            receipt.Reason.Should().BeNull();
            receipt.Kind.Should().Be(NotificationKind.GuildApplicationAccepted);
            (await http.PutAsJsonAsync(readUrl, new { read = true })).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await http.PutAsJsonAsync($"{InboxUrl}/read", bulk)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await inbox.GetSummaryAsync()).Value.LatestId.Should().Be(accepted.Id);
            (await database.Context.PlayerNotifications.AnyAsync(x => x.Read)).Should().BeFalse();

            http.DefaultRequestHeaders.Remove("X-Test-Player");
            http.DefaultRequestHeaders.Add("X-Test-Player", applicant.ToString());
            var message = (await inbox.GetAsync()).Value.Data.Single();
            message.Id.Should().Be(refused.Id);
            message.Kind.Should().Be(NotificationKind.GuildApplicationRefused);
            message.CreatedAt.Should().Be(_transitionAt);
            message.GuildName.Should().Be("Test Guild");
            message.Reason.Should().Be(refused.Reason);
            var summary = (await inbox.GetSummaryAsync()).Value;
            summary.PlayerId.Should().Be(applicant);
            summary.LatestId.Should().Be(refused.Id);
            summary.UnreadCount.Should().Be(1);
            summary.Guilds.Should().ContainSingle(x => x.GuildId == _guild && x.UnreadCount == 1);
        }, manager: true);
    }

    [Test]
    public async Task Notifications_ShouldPageAndMarkOnlyMessagesThroughTheSeenId()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, _) =>
        {
            var player = new PlayerId(2);
            var other = new GuildId(2);
            var db = database.Context;
            db.Guilds.Add(new Guild
            {
                Id = other,
                Info = GuildInfo.TryCreate("Other Guild", "OTHER", "Another guild", Color.White, _createdAt).Value,
                Requirements = default, Status = Guild.EGuildStatus.Unverified, DiscordInfo = default
            });
            await db.SaveChangesAsync();

            async Task<NotificationId> AddAsync(GuildId guild)
            {
                var notification = PlayerNotification.GuildApplicationRefused(player, guild, _transitionAt);
                db.PlayerNotifications.Add(notification);
                await db.SaveChangesAsync();
                return notification.Id;
            }

            var http = client.HttpClient;
            http.DefaultRequestHeaders.Add("X-Test-Player", player.ToString());
            var inbox = client.Notifications;
            var empty = (await inbox.GetSummaryAsync()).Value;
            empty.LatestId.Should().BeNull();
            empty.UnreadCount.Should().Be(0);
            empty.Guilds.Should().BeEmpty();

            var oldest = await AddAsync(_guild);
            var second = await AddAsync(other);
            var third = await AddAsync(_guild);
            var firstPage = (await inbox.GetAsync(pageSize: 2)).Value;
            firstPage.Data.Select(x => x.Id).Should().Equal(third, second);
            firstPage.NextBeforeId.Should().Be(second);
            var newest = await AddAsync(_guild);
            var older = (await inbox.GetAsync(new Filters(BeforeId: firstPage.NextBeforeId), 2)).Value;
            older.Data.Select(x => x.Id).Should().Equal(oldest);
            older.NextBeforeId.Should().BeNull();

            (await inbox.MarkReadAsync(third, other)).IsFailure.Should().BeTrue();
            (await inbox.GetSummaryAsync()).Value.UnreadCount.Should().Be(4);
            (await inbox.MarkReadAsync(third, _guild)).IsSuccess.Should().BeTrue();
            (await inbox.MarkReadAsync(third, _guild)).IsSuccess.Should().BeTrue();
            var summary = (await inbox.GetSummaryAsync()).Value;
            summary.LatestId.Should().Be(newest);
            summary.Guilds.Select(x => x.LatestId).Should().Equal(newest, second);
            summary.Guilds.Select(x => x.UnreadCount).Should().Equal(1, 1);
            summary.UnreadCount.Should().Be(2);
            (await inbox.GetAsync(new Filters(_guild, UnreadOnly: true))).Value.Data.Select(x => x.Id)
                .Should().Equal(newest);

            (await inbox.SetReadAsync(third, false)).IsSuccess.Should().BeTrue();
            (await inbox.GetAsync(new Filters(UnreadOnly: true))).Value.Data.Select(x => x.Id)
                .Should().Equal(newest, third, second);
            (await inbox.SetReadAsync(second, true)).IsSuccess.Should().BeTrue();
            (await inbox.GetAsync(new Filters(other))).Value.Data.Single().Read.Should().BeTrue();
            (await inbox.MarkReadAsync(newest)).IsSuccess.Should().BeTrue();
            var read = (await inbox.GetSummaryAsync()).Value;
            read.UnreadCount.Should().Be(0);
            read.LatestId.Should().Be(newest);
            (await inbox.GetAsync(new Filters(UnreadOnly: true))).Value.Data.Should().BeEmpty();
            (await inbox.GetAsync()).Value.Data.Should().HaveCount(4).And.OnlyContain(x => x.Read);

            foreach (var invalid in new[] { "pageSize=0", "pageSize=101", "beforeId=0", "beforeId=invalid" })
                (await http.GetAsync($"{InboxUrl}?{invalid}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await http.PutAsJsonAsync($"{InboxUrl}/{newest}/read", new { })).StatusCode.Should()
                .Be(HttpStatusCode.BadRequest);
            (await http.PutAsJsonAsync($"{InboxUrl}/read", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        });
    }
}