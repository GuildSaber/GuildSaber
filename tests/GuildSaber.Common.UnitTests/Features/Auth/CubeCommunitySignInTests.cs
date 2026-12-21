using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Features.Players;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public partial class CubeCommunitySignInTests
{
    private const string ReturnUrl = "http://localhost:5044/auth";
    private const string Steam = "76561198000000000";
    private const string OtherSteam = "76561198000000001";
    private const string MetaPC = "1122334455667788";
    private const string Discord = "186156892379283456";
    private const string OtherDiscord = "286156892379283456";

    private sealed record Account(string Provider, string Id);

    [Test]
    public Task SignIn_ShouldVerifyCodeAndRefreshOnePlayerWithoutReimportingScores()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            issuer.GameAccount = new { platform = "steam", id = Steam, name = "Player" };
            var callback = await GetCallbackAsync(client, issuer);
            var signedIn = await client.GetAsync(callback.Headers.Location);

            signedIn.StatusCode.Should().Be(HttpStatusCode.Redirect);
            signedIn.Headers.Location!.OriginalString.Should().Be($"{ReturnUrl}?type=auth&status=200");
            var player = await db.Players.SingleAsync();

            player.Info.Username.Should().Be("Alice");
            player.IsManager.Should().BeFalse();
            player.LinkedAccounts.BeatLeaderId.Should().BeNull();
            player.LinkedAccounts.ScoreSaberId.ToString().Should().Be(Steam);
            player.LinkedAccounts.DiscordId.ToString().Should().Be(Discord);
            player.LinkedAccounts.SteamId.ToString().Should().Be(Steam);
            player.CubeCommunityId.ToString().Should().Be(issuer.Subject);
            queue.Count.Should().Be(1);

            using var replay = new HttpRequestMessage(HttpMethod.Get, callback.Headers.Location);

            replay.Headers.Add("Cookie", GetTicketCookie(callback));
            (await client.SendAsync(replay)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            (await db.Sessions.CountAsync()).Should().Be(1);
            Guid ticketId = await db.ConsumedCubeCommunityTickets
                .Select(x => x.Id)
                .SingleAsync();

            ticketId.Version.Should().Be(7);

            issuer.Name = "Alice Updated";
            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var updated = await db.Players.SingleAsync();

            updated.Id.Should().Be(player.Id);
            updated.Info.Username.Should().Be("Alice Updated");
            updated.Info.CreatedAt.Should().Be(player.Info.CreatedAt);
            updated.LinkedAccounts.DiscordId.Should().Be(player.LinkedAccounts.DiscordId);
            queue.Count.Should().Be(1);

            issuer.Accounts =
                [new Account("scoresaber", Steam), new Account("beatleader", Steam), new Account("steam", Steam)];
            var refresh = await SignInAsync(client, issuer, link: true);

            refresh.Headers.Location!.OriginalString.Should().Be($"{ReturnUrl}?type=ccLink&status=200");
            var refreshed = await db.Players.SingleAsync();

            refreshed.LinkedAccounts.BeatLeaderId.ToString().Should().Be(Steam);
            refreshed.IsManager.Should().BeTrue();
            (await db.Sessions.CountAsync()).Should().Be(2);
            queue.Count.Should().Be(2);
        });

    [Test]
    public Task SignIn_ShouldFollowTheSameSubjectWhenBothLeaderboardAccountsChange()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", Steam), new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();

            queue.Count.Should().Be(2);

            issuer.Accounts = [new Account("beatleader", OtherSteam), new Account("scoresaber", MetaPC)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var updated = await db.Players.SingleAsync();

            updated.Id.Should().Be(player.Id);
            updated.CubeCommunityId.Should().Be(player.CubeCommunityId);
            updated.LinkedAccounts.BeatLeaderId.ToString().Should().Be(OtherSteam);
            updated.LinkedAccounts.ScoreSaberId.ToString().Should().Be(MetaPC);
            updated.LinkedAccounts.SteamId.ToString().Should().Be(OtherSteam);
            updated.LinkedAccounts.MetaPCId.ToString().Should().Be(MetaPC);
            (await db.Sessions.CountAsync(x => x.PlayerId == player.Id)).Should().Be(2);
            queue.Count.Should().Be(4);
        });

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task SignIn_ShouldRejectAnOlderCallbackAfterChangingTheLeaderboardAccount(bool sameIssueTime)
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam)];
            var pending = await GetCallbackAsync(client, issuer, redirect: false);

            issuer.SameIssueTime = sameIssueTime;
            issuer.Accounts = [new Account("scoresaber", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await CompleteTicketAsync(client, pending)).Should().Be(HttpStatusCode.Unauthorized);

            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.ScoreSaberId.ToString().Should().Be(OtherSteam);
            (await db.Sessions.CountAsync()).Should().Be(1);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignIn_SameIssueTime_ShouldAllowIdenticalLinksButRejectManagerEscalation()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.SameIssueTime = true;
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("steam", Steam)];
            var pending = await GetCallbackAsync(client, issuer, redirect: false);

            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await CompleteTicketAsync(client, pending)).Should().Be(HttpStatusCode.Unauthorized);

            (await db.Players.SingleAsync()).IsManager.Should().BeFalse();
            (await db.Sessions.CountAsync()).Should().Be(2);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignInAndRefresh_ShouldMoveBotAccessToTheVerifiedDiscordAccount()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            var originalId = DiscordId.TryParse(Discord).Value;
            var replacementId = DiscordId.TryParse(OtherDiscord).Value;

            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();
            var pending = await GetCallbackAsync(client, issuer, redirect: false);

            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", OtherDiscord)];
            issuer.DiscordId = OtherDiscord;
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await CompleteTicketAsync(client, pending)).Should().Be(HttpStatusCode.Unauthorized);
            (await db.Players.FindByDiscordAsync(originalId, default)).Should().BeNull();
            (await db.Players.FindByDiscordAsync(replacementId, default)).Should().Be(player.Id);

            issuer.Accounts = [new Account("scoresaber", Steam)];
            issuer.DiscordId = Discord;
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            (await db.Players.FindByDiscordAsync(replacementId, default)).Should().BeNull();
            (await db.Players.FindByDiscordAsync(originalId, default)).Should().Be(player.Id);
            (await db.Players.SingleAsync()).LinkedAccounts.Should().Be(player.LinkedAccounts);
            (await db.Sessions.CountAsync()).Should().Be(2);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task Refresh_ShouldTransferOnlyDiscordAndRejectAnOlderCallbackFromThePreviousOwner()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var first = await db.Players.SingleAsync();
            var pending = await GetCallbackAsync(client, issuer, redirect: false);

            issuer.Subject = "second";
            issuer.Accounts = [new Account("scoresaber", OtherSteam), new Account("discord", OtherDiscord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var second = await db.Players.SingleAsync(x => x.Id != first.Id);

            issuer.Accounts = [new Account("scoresaber", OtherSteam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);

            (await CompleteTicketAsync(client, pending)).Should().Be(HttpStatusCode.Unauthorized);
            var former = await db.Players.SingleAsync(x => x.Id == first.Id);

            former.CubeCommunityId.Should().Be(first.CubeCommunityId);
            former.LinkedAccounts.Should().Be(first.LinkedAccounts with { DiscordId = null });
            var current = await db.Players.SingleAsync(x => x.Id == second.Id);

            current.CubeCommunityId.Should().Be(second.CubeCommunityId);
            current.LinkedAccounts.Should()
                .Be(second.LinkedAccounts with { DiscordId = first.LinkedAccounts.DiscordId });
            (await db.Players.FindByDiscordAsync(DiscordId.TryParse(Discord).Value, default)).Should().Be(second.Id);
            (await db.Players.FindByDiscordAsync(DiscordId.TryParse(OtherDiscord).Value, default)).Should().BeNull();
            (await db.Sessions.CountAsync()).Should().Be(2);
            queue.Count.Should().Be(2);
        });

    [Test]
    public Task SignIn_ShouldRollBackDiscordTransferWhenSessionCreationFails()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var first = await db.Players.SingleAsync();

            issuer.Subject = "second";
            issuer.Accounts = [new Account("scoresaber", OtherSteam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var second = await db.Players.SingleAsync(x => x.Id != first.Id);
            var discordId = DiscordId.TryParse(Discord).Value;

            (await db.Players.FindByDiscordAsync(discordId, default)).Should().Be(second.Id);

            issuer.Subject = first.CubeCommunityId.ToString();
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            (await db.Players.FindByDiscordAsync(discordId, default)).Should().Be(second.Id);
            (await db.Players.SingleAsync(x => x.Id == first.Id)).LinkedAccounts.DiscordId.Should().BeNull();
            (await db.Sessions.CountAsync()).Should().Be(2);
            queue.Count.Should().Be(2);
        }, maxSessions: 1);

    [Test]
    public Task Refresh_ShouldWaitForConcurrentSessionRevocationBeforeUpdatingLinks()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            var link = await GetCallbackAsync(client, issuer, redirect: false, link: true);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var token = timeout.Token;
            await using var transaction = await db.Database.BeginTransactionAsync(token);

            await db.Sessions.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsValid, false), token);
            var refresh = client.GetAsync(link.Headers.Location, token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, refresh, token);
            await transaction.CommitAsync(token);

            (await refresh).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await db.Players.SingleAsync(token)).LinkedAccounts.DiscordId.Should().BeNull();
            (await db.ConsumedCubeCommunityTickets.CountAsync(token)).Should().Be(1);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task Refresh_AfterLogout_ShouldReturnToWebsiteWithoutBindingAccounts()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            var link = await GetCallbackAsync(client, issuer, link: true);

            (await client.PostAsync("/auth/logout", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var expired = await client.GetAsync(link.Headers.Location);

            expired.Headers.Location!.OriginalString.Should()
                .Be($"{ReturnUrl}?type=ccLink&status=401&error=session_expired");
            (await db.Players.SingleAsync()).LinkedAccounts.DiscordId.Should().BeNull();
            (await db.Sessions.AnyAsync(x => x.IsValid)).Should().BeFalse();
            queue.Count.Should().Be(1);
        });

    [Test]
    [Arguments("beatleader")]
    [Arguments("scoresaber")]
    public Task SignIn_ShouldRejectAnotherSubjectWithTheSameGameAndDiscordAccounts(string provider)
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account(provider, Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var original = await db.Players.SingleAsync();

            issuer.Subject = "another-subject";
            using var conflict = await SignInAsync(client, issuer, redirect: false);

            conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var problem = await conflict.Content.ReadFromJsonAsync<JsonElement>();

            problem.GetProperty("code").GetString().Should().Be("account_conflict");
            problem.GetProperty("reason").GetString().Should().Be("game_account_in_use");
            problem.GetProperty("detail").GetString().Should().Be(
                "One of your game accounts is already linked to another GuildSaber profile. " +
                "Contact a GuildSaber manager to resolve this conflict.");

            using var refresh = await SignInAsync(client, issuer, link: true);

            refresh.Headers.Location!.OriginalString.Should()
                .Be($"{ReturnUrl}?type=ccLink&status=409&error=account_conflict&reason=profile_mismatch");

            var player = await db.Players.SingleAsync();

            player.CubeCommunityId.Should().Be(original.CubeCommunityId);
            player.LinkedAccounts.Should().Be(original.LinkedAccounts);
            (await db.Sessions.SingleAsync()).PlayerId.Should().Be(original.Id);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignIn_WhenRegistrationIsPaused_ShouldAllowOnlyExistingSubjects()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            var steam = SteamId.TryParse(Steam).Value;
            var player = new Player
            {
                CubeCommunityId = CubeCommunityId.TryParse(issuer.Subject).Value,
                Info = new PlayerInfo("Previous name", "", "FR", DateTimeOffset.UnixEpoch),
                LinkedAccounts = new PlayerLinkedAccounts { SteamId = steam, ScoreSaberId = steam },
                Platform = Player.EPlatform.Steam,
                SubscriptionInfo = default
            };

            db.Players.Add(player);
            await db.SaveChangesAsync();

            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            issuer.Subject = "new-player";
            issuer.Accounts = [new Account("scoresaber", OtherSteam)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=registration_disabled");
            (await db.Players.SingleAsync()).Id.Should().Be(player.Id);
            (await db.Sessions.SingleAsync()).PlayerId.Should().Be(player.Id);
            queue.Count.Should().Be(0);
        }, allowRegistration: false);

    [Test]
    [Arguments("/auth/logout", HttpStatusCode.Redirect, 2)]
    [Arguments("/auth/logout-all", HttpStatusCode.Unauthorized, 1)]
    public Task Logout_ShouldRevokeOnlyTheRequestedSessionsIncludingCachedOnes(
        string route, HttpStatusCode previousSessionStatus, int remainingSessions)
        => RunAsync(async (client, issuer, db, _) =>
        {
            const string cookiePrefix = SessionCookieDefaults.DevelopmentCookieName + "=";
            var otherPlayer = await SignInAndCacheSessionAsync(OtherSteam);

            issuer.Subject = "second";
            var previous = await SignInAndCacheSessionAsync(Steam);
            var current = await SignInAndCacheSessionAsync(Steam);

            (await db.Sessions.CountAsync(x => x.IsValid)).Should().Be(3);

            using var logout = await client.PostAsync(route, null);

            logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
            logout.Headers.GetValues("Set-Cookie").Should().Contain(x => x.StartsWith(cookiePrefix + ";"));
            (await db.Sessions.CountAsync(x => x.IsValid)).Should().Be(remainingSessions);
            (await CheckSessionAsync(current)).Should().Be(HttpStatusCode.Unauthorized);
            (await CheckSessionAsync(previous)).Should().Be(previousSessionStatus);
            (await CheckSessionAsync(otherPlayer)).Should().Be(HttpStatusCode.Redirect);

            async Task<string> SignInAndCacheSessionAsync(string account)
            {
                issuer.Accounts = [new Account("scoresaber", account)];
                using var signedIn = await SignInAsync(client, issuer, redirect: false);

                signedIn.StatusCode.Should().Be(HttpStatusCode.NoContent);
                using var challenge = await client.GetAsync("/auth/link/cc");

                challenge.StatusCode.Should().Be(HttpStatusCode.Redirect);
                return signedIn.Headers
                    .GetValues("Set-Cookie")
                    .Single(x => x.StartsWith(cookiePrefix))
                    .Split(';')[0];
            }

            async Task<HttpStatusCode> CheckSessionAsync(string cookie)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/auth/link/cc");

                request.Headers.Add("Cookie", cookie);
                using var response = await client.SendAsync(request);

                return response.StatusCode;
            }
        });

    [Test]
    public Task SignIn_WhenOutOfSessions_ShouldRollBackProfileChangesAndNewImports()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("beatleader", Steam)];
            issuer.Name = "Should not persist";
            var blocked = await SignInAsync(client, issuer);

            blocked.Headers.Location!.Query.Should().Contain("status=429&error=too_many_sessions");
            var player = await db.Players.SingleAsync();

            player.Info.Username.Should().Be("Alice");
            player.LinkedAccounts.BeatLeaderId.Should().BeNull();
            (await db.Sessions.CountAsync()).Should().Be(1);
            queue.Count.Should().Be(1);
        }, maxSessions: 1);

    [Test]
    [Arguments("scoresaber")]
    [Arguments("beatleader")]
    public Task SignIn_ConcurrentSubjectsCannotClaimTheSameGameAccount(string provider)
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam)];
            var first = await GetCallbackAsync(client, issuer, redirect: false);

            issuer.Subject = "second";
            issuer.Accounts = [new Account(provider, Steam), new Account("steam", OtherSteam)];
            var second = await GetCallbackAsync(client, issuer, redirect: false);
            var statuses = await Task.WhenAll(CompleteTicketAsync(client, first), CompleteTicketAsync(client, second));

            statuses.Should().BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
            (await db.Players.CountAsync()).Should().Be(1);
            (await db.Sessions.CountAsync()).Should().Be(1);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignIn_ConcurrentDiscordSwapShouldKeepBothPlayerIdentities()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var first = await db.Players.SingleAsync();

            issuer.Subject = "second";
            issuer.Accounts = [new Account("scoresaber", OtherSteam), new Account("discord", OtherDiscord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var second = await db.Players.SingleAsync(x => x.Id != first.Id);

            issuer.Accounts = [new Account("scoresaber", OtherSteam), new Account("discord", Discord)];
            var toSecond = await GetCallbackAsync(client, issuer, redirect: false);

            issuer.Subject = first.CubeCommunityId.ToString();
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", OtherDiscord)];
            var toFirst = await GetCallbackAsync(client, issuer, redirect: false);

            var statuses = await Task.WhenAll(CompleteTicketAsync(client, toFirst),
                CompleteTicketAsync(client, toSecond));

            statuses.Should().Equal(HttpStatusCode.NoContent, HttpStatusCode.NoContent);
            (await db.Players.FindByDiscordAsync(DiscordId.TryParse(Discord).Value, default)).Should().Be(second.Id);
            (await db.Players.FindByDiscordAsync(DiscordId.TryParse(OtherDiscord).Value, default)).Should()
                .Be(first.Id);
            (await db.Players.CountAsync()).Should().Be(2);
            queue.Count.Should().Be(2);
        });

    [Test]
    public Task SignIn_ShouldRejectInvalidClaimsBeforeAnyWrites()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            (await client.GetAsync("/auth/login/cc?returnUrl=https://example.com")).StatusCode
                .Should().Be(HttpStatusCode.BadRequest);
            (await client.GetAsync("/auth/link/cc")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.GetAsync("/auth/login/beatleader")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.GetAsync("/auth/login/discord")).StatusCode.Should().Be(HttpStatusCode.NotFound);

            issuer.Accounts = [];
            (await SignInAsync(client, issuer)).Headers.Location!.OriginalString.Should()
                .Be($"{ReturnUrl}?type=auth&status=422&error=game_account_required");
            issuer.Accounts = [new Account("steam", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should()
                .Be(HttpStatusCode.UnprocessableEntity);
            issuer.Accounts = null;
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            issuer.Accounts = [new Account("beatleader", "malformed")];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            issuer.Accounts = [new Account("scoresaber", "711")];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("steam", "+" + Steam)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", "0" + Discord)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("scoresaber", OtherSteam)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should()
                .Be("?type=auth&status=409&error=account_conflict&reason=conflicting_links");
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("discord", Discord)];
            issuer.DiscordId = "777";
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=account_conflict");
            (await db.Players.AnyAsync()).Should().BeFalse();
            (await db.Sessions.AnyAsync()).Should().BeFalse();
            (await db.ConsumedCubeCommunityTickets.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        });

    [Test]
    public Task SignIn_ShouldRejectMalformedGameAccountsEvenWhenTheLinkedAccountsAreValid()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("steam", Steam)];
            foreach (var malformed in new object[]
                     {
                         new { id = Steam },
                         new { platform = "oculus" },
                         new { platform = "oculus", id = "+" + MetaPC },
                         new { platform = "oculus", id = "0" + MetaPC },
                         new { platform = "oculus", id = MetaPC + " " },
                         new { platform = "steam", id = "711" },
                         new { platform = "steam", id = "+" + Steam }
                     })
            {
                issuer.GameAccount = malformed;
                (await SignInAsync(client, issuer)).Headers.Location!.Query.Should()
                    .Be("?type=auth&status=401&error=authentication_failed");
            }

            (await db.Players.AnyAsync()).Should().BeFalse();
            (await db.Sessions.AnyAsync()).Should().BeFalse();
            (await db.ConsumedCubeCommunityTickets.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        });

    [Test]
    public Task SignIn_ShouldAcceptNullGameAccountsAndLeaveUnrecognizedOculusIdsUnclassified()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", ScoreSaberNative)];
            issuer.GameAccount = JsonSerializer.SerializeToElement<object?>(null);
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            issuer.GameAccount = new { platform = "oculus", id = "711" };
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();

            player.Platform.Should().Be(Player.EPlatform.Unknown);
            player.LinkedAccounts.MetaPCId.Should().BeNull();
            player.LinkedAccounts.BeatLeaderNativeId.Should().BeNull();
            player.LinkedAccounts.ScoreSaberId.ToString().Should().Be(ScoreSaberNative);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignIn_ShouldRejectConflictsAndChangedSessionsWithoutChangingOwnership()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var link = await GetCallbackAsync(client, issuer, link: true);
            var original = await db.Players.SingleAsync();

            issuer.Subject = "someone-else";
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should()
                .Be("?type=auth&status=409&error=account_conflict&reason=game_account_in_use");
            issuer.Accounts = [new Account("scoresaber", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            using var switched = new HttpRequestMessage(HttpMethod.Get, link.Headers.Location);

            switched.Headers.Add("Cookie", GetTicketCookie(link));
            (await client.SendAsync(switched)).Headers.Location!.Query.Should().Contain("error=session_changed");
            issuer.Accounts =
                [new Account("scoresaber", MetaPC), new Account("beatleader", Steam), new Account("discord", Discord)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=account_conflict");

            (await db.Players.CountAsync()).Should().Be(2);
            (await db.Sessions.CountAsync()).Should().Be(2);
            (await db.Players.SingleAsync(x => x.Id == original.Id)).LinkedAccounts.Should()
                .Be(original.LinkedAccounts);
            var other = await db.Players.SingleAsync(x => x.Id != original.Id);

            other.LinkedAccounts.ScoreSaberId.ToString().Should().Be(OtherSteam);
            other.LinkedAccounts.BeatLeaderId.Should().BeNull();
            other.LinkedAccounts.DiscordId.Should().BeNull();
            queue.Count.Should().Be(2);
        });

    [Test]
    public Task SignIn_ShouldValidateTheSignedTokenAndProtectedState()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam)];
            foreach (var invalid in new[] { "nonce", "issuer", "audience", "expiry", "signature", "state", "denied" })
            {
                issuer.Invalid = invalid;
                var response = await GetCallbackAsync(client, issuer);

                if (response.StatusCode == HttpStatusCode.Redirect)
                    response.Headers.Location!.OriginalString.Should().Be(
                        $"{ReturnUrl}?type=auth&status=401&error=authentication_failed", invalid);
                else
                    response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, invalid);
            }

            (await db.Players.AnyAsync()).Should().BeFalse();
            (await db.Sessions.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        });
}