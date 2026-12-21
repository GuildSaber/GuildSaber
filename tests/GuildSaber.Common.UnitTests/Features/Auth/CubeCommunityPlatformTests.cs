using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Players;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public partial class CubeCommunitySignInTests
{
    private const string ScoreSaberNative = "9151344419390780414";

    [Test]
    public async Task SignInAndRefresh_ShouldInvalidateCachedScoreSaberAliases()
    {
        using var lookup = new PlatformPlayerLookup();

        await RunAsync(async (client, issuer, db, _) =>
        {
            var steam = SteamId.TryParse(Steam).Value;
            var previous = SteamId.TryParse(OtherSteam).Value;
            var current = ScoreSaberNativeId.TryParse(ScoreSaberNative).Value;

            (await lookup.FindByPlatformAsync(db, previous, default)).Should().BeNull();

            issuer.Accounts = [new Account("steam", Steam), new Account("scoresaber", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var playerId = await db.Players
                .Select(x => x.Id)
                .SingleAsync();

            (await lookup.FindByPlatformAsync(db, previous, default)).Should().Be(playerId);
            (await lookup.FindByPlatformAsync(db, current, default)).Should().BeNull();

            issuer.Accounts = [new Account("steam", Steam), new Account("scoresaber", ScoreSaberNative)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);

            (await lookup.FindByPlatformAsync(db, previous, default)).Should().BeNull();
            (await lookup.FindByPlatformAsync(db, current, default)).Should().Be(playerId);
            (await lookup.FindByPlatformAsync(db, steam, default)).Should().Be(playerId);
        }, lookup: lookup);
    }

    [Test]
    [Arguments(Steam)]
    [Arguments(MetaPC)]
    public Task SignIn_ShouldResolveThePlatformFromScoreSaberAlone(string id)
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", id)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var player = await db.Players.SingleAsync();
            var platform = PlatformAccountId.TryParse(id).Value;

            player.LinkedAccounts.ScoreSaberId.ToString().Should().Be(id);
            player.LinkedAccounts.SteamId.Should().Be(platform.SteamId);
            player.LinkedAccounts.MetaPCId.Should().Be(platform.MetaPCId);
            player.LinkedAccounts.BeatLeaderNativeId.Should().BeNull();
            player.LinkedAccounts.ScoreSaberNativeId.Should().BeNull();
            player.LinkedAccounts.BeatLeaderId.Should().BeNull();
            player.IsManager.Should().BeFalse();
            (await db.FindByPlatformAsync(platform, default)).Should().Be(player.Id);
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignIn_ShouldResolveANativeScoreSaberIdAsItsOwnPlatform()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", ScoreSaberNative)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            var player = await db.Players.SingleAsync();
            var scoreSaber = JsonSerializer.Deserialize<ScoreSaberId>($"\"{ScoreSaberNative}\"");
            var platform = scoreSaber.PlatformAccountId;

            platform.Kind.Should().Be(PlatformAccountId.Platform.ScoreSaberNative);
            (await db.FindByPlatformAsync(platform, default)).Should().Be(player.Id);
            player.LinkedAccounts.ScoreSaberId.Should().Be(scoreSaber);
            player.LinkedAccounts.ScoreSaberNativeId.Should().Be(platform.ScoreSaberNativeId);
            player.LinkedAccounts.SteamId.Should().BeNull();
            player.LinkedAccounts.MetaPCId.Should().BeNull();
            player.LinkedAccounts.BeatLeaderNativeId.Should().BeNull();
            player.LinkedAccounts.BeatLeaderId.Should().BeNull();
            player.IsManager.Should().BeFalse();

            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await db.FindByPlatformAsync(platform, default)).Should().Be(player.Id);
            issuer.Accounts = [new Account("beatleader", ScoreSaberNative)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=authentication_failed");
            queue.Count.Should().Be(1);
        });

    [Test]
    [Arguments(Steam)]
    [Arguments(MetaPC)]
    public Task Refresh_ShouldKeepTheNativeScoreSaberLookupWhenThePublicIdChanges(string id)
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", ScoreSaberNative)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var playerId = await db.Players
                .Select(x => x.Id)
                .SingleAsync();

            issuer.Accounts = [new Account("scoresaber", id)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);

            var native = ScoreSaberNativeId.TryParse(ScoreSaberNative).Value;
            var current = PlatformAccountId.TryParse(id).Value;

            (await db.FindByPlatformAsync(native, default)).Should().Be(playerId);
            (await db.FindByPlatformAsync(current, default)).Should().Be(playerId);
            queue.Count.Should().Be(2);
        });

    [Test]
    public Task SignIn_ShouldReserveTheNativeLookupUntilCubeCommunityVerifiesAnotherNativeId()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", ScoreSaberNative)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();

            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            issuer.Subject = "someone-else";
            issuer.Accounts = [new Account("scoresaber", ScoreSaberNative)];
            (await SignInAsync(client, issuer)).Headers.Location!.Query.Should().Contain("error=account_conflict");
            var native = ScoreSaberNativeId.TryParse(ScoreSaberNative).Value;

            (await db.FindByPlatformAsync(native, default)).Should().Be(player.Id);
            queue.Count.Should().Be(2);

            var replacement = ScoreSaberNativeId.TryCreate(9151344419390780415).Value;

            issuer.Subject = player.CubeCommunityId.ToString();
            issuer.Accounts = [new Account("scoresaber", replacement.ToString())];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await db.FindByPlatformAsync(native, default)).Should().BeNull();
            (await db.FindByPlatformAsync(replacement, default)).Should().Be(player.Id);
            queue.Count.Should().Be(3);
        });

    [Test]
    public Task SignIn_ShouldKeepTheExplicitPlatformWhenScoreSaberUsesAnotherAccount()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("scoresaber", Steam), new Account("steam", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.SteamId.ToString().Should().Be(OtherSteam);
            player.LinkedAccounts.ScoreSaberId.ToString().Should().Be(Steam);
            player.IsManager.Should().BeFalse();
            queue.Count.Should().Be(1);
        });

    [Test]
    public Task SignIn_ShouldRejectASteamIdAlreadyOwnedThroughScoreSaber()
        => RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.DiscordId = Discord;
            issuer.Accounts = [new Account("beatleader", Steam), new Account("scoresaber", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var owner = await db.Players.SingleAsync();

            owner.LinkedAccounts.SteamId.ToString().Should().Be(Steam);

            issuer.Subject = "bob";
            issuer.Accounts =
            [
                new Account("steam", OtherSteam),
                new Account("beatleader", "76561198000000002"),
                new Account("scoresaber", "76561198000000003")
            ];
            using var conflict = await SignInAsync(client, issuer, redirect: false);

            conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var problem = await conflict.Content.ReadFromJsonAsync<JsonElement>();

            problem.GetProperty("code").GetString().Should().Be("account_conflict");
            problem.GetProperty("reason").GetString().Should().Be("game_account_in_use");

            var alias = SteamId.TryParse(OtherSteam).Value;

            (await db.FindByPlatformAsync(alias, default)).Should().Be(owner.Id);
            (await db.Players.SingleAsync()).LinkedAccounts.Should().Be(owner.LinkedAccounts);
            (await db.Sessions.SingleAsync()).PlayerId.Should().Be(owner.Id);
            queue.Count.Should().Be(2);
        });

    [Test]
    [Arguments("beatleader", "scoresaber")]
    [Arguments("scoresaber", "beatleader")]
    public Task SignIn_ShouldKeepTheLinkedSteamAccountWhenAddingMetaPC(string steamProvider, string metaProvider)
        => RunAsync(async (client, issuer, db, _) =>
        {
            issuer.Accounts = [new Account(steamProvider, Steam), new Account("steam", OtherSteam)];
            issuer.GameAccount = new { platform = "steam", id = Steam, name = "Player" };
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await db.Players.SingleAsync()).LinkedAccounts.SteamId.ToString().Should().Be(OtherSteam);

            issuer.Accounts = [new Account(steamProvider, Steam), new Account(metaProvider, MetaPC)];
            issuer.GameAccount = null;
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.SteamId.ToString().Should().Be(OtherSteam);
            player.LinkedAccounts.MetaPCId.ToString().Should().Be(MetaPC);
            player.IsManager.Should().BeFalse();
        });

    [Test]
    [Arguments("steam", Steam, OtherSteam, "76561198000000002")]
    [Arguments("oculus", MetaPC, "1122334455667789", "1122334455667790")]
    public Task Refresh_ShouldPreferTheExplicitPlatformThenBeatLeaderThenScoreSaber(
        string platform, string beatLeader, string scoreSaber, string direct)
        => RunAsync(async (client, issuer, db, _) =>
        {
            issuer.Accounts = [new Account("scoresaber", scoreSaber)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();
            var fallback = PlatformAccountId.TryParse(scoreSaber).Value;

            player.LinkedAccounts.SteamId.Should().Be(fallback.SteamId);
            player.LinkedAccounts.MetaPCId.Should().Be(fallback.MetaPCId);
            (await db.FindByPlatformAsync(fallback, default)).Should().Be(player.Id);

            issuer.Accounts = [new Account("scoresaber", scoreSaber), new Account("beatleader", beatLeader)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            var preferred = PlatformAccountId.TryParse(beatLeader).Value;
            var linked = await db.Players.SingleAsync();

            linked.LinkedAccounts.SteamId.Should().Be(preferred.SteamId);
            linked.LinkedAccounts.MetaPCId.Should().Be(preferred.MetaPCId);
            linked.IsManager.Should().BeFalse();
            (await db.FindByPlatformAsync(fallback, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(preferred, default)).Should().Be(player.Id);

            issuer.GameAccount = new { platform, id = direct, name = "Player" };
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            var refreshed = await db.Players.SingleAsync();
            var explicitId = PlatformAccountId.TryParse(direct).Value;

            refreshed.LinkedAccounts.SteamId.Should().Be(explicitId.SteamId);
            refreshed.LinkedAccounts.MetaPCId.Should().Be(explicitId.MetaPCId);
            refreshed.LinkedAccounts.BeatLeaderId.ToString().Should().Be(beatLeader);
            refreshed.LinkedAccounts.ScoreSaberId.ToString().Should().Be(scoreSaber);
            (await db.FindByPlatformAsync(fallback, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(preferred, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(explicitId, default)).Should().Be(player.Id);

            issuer.Accounts = [new Account("scoresaber", direct), new Account("beatleader", direct)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            (await db.FindByPlatformAsync(fallback, default)).Should().BeNull();
            (await db.FindByPlatformAsync(preferred, default)).Should().BeNull();
            (await db.FindByPlatformAsync(explicitId, default)).Should().Be(player.Id);
            (await db.Sessions.CountAsync()).Should().Be(1);
        });

    [Test]
    [Arguments(Steam)]
    [Arguments("711")]
    [Arguments(MetaPC)]
    public async Task SignIn_ShouldResolveLinkedPlatformsAndImportOnlyTheMainBeatLeaderAccount(string verified)
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = MetaPC };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", verified)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            handler.Requests.Should().BeEmpty();
            await queue.RunNextAsync();

            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.BeatLeaderId.ToString().Should().Be(verified);
            player.LinkedAccounts.SteamId.ToString().Should().Be(Steam);
            player.LinkedAccounts.MetaPCId.ToString().Should().Be(links.oculusPCId);
            player.LinkedAccounts.BeatLeaderNativeId.ToString().Should().Be(links.questId);
            player.IsManager.Should().BeFalse();
            player.Info.Country.Should().Be("FR");
            player.HmdId.Should().NotBeNull();
            var native = BeatLeaderNativeId.TryCreate(711).Value;

            (await db.FindByPlatformAsync(native, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(SteamId.TryParse(Steam).Value, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(MetaPCId.TryParse(MetaPC).Value, default)).Should().Be(player.Id);
            handler.Requests.Should().Equal($"/player/{verified}", $"/player/{Steam}/scores");

            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            var refreshed = await db.Players.SingleAsync();

            refreshed.Id.Should().Be(player.Id);
            refreshed.LinkedAccounts.Should().Be(player.LinkedAccounts);
            refreshed.IsManager.Should().BeFalse();
            handler.Requests.Should().Equal($"/player/{verified}", $"/player/{Steam}/scores", $"/player/{verified}");
        }, beatLeader: handler);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SignIn_ShouldResolveLinkedPlatformsAndImportScoresWithoutBeatLeaderStats(bool omitStats)
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = MetaPC };
        using var handler = new BeatLeaderHandler(()
            => BeatLeaderProfileResponse.WithoutStats(Steam, links, omitStats));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", links.questId)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();

            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.BeatLeaderId.ToString().Should().Be(links.questId);
            player.LinkedAccounts.SteamId.ToString().Should().Be(Steam);
            player.Info.Country.Should().Be("FR");
            player.HmdId.Should().BeNull();
            handler.Requests.Should().Equal($"/player/{links.questId}", $"/player/{Steam}/scores");
        }, beatLeader: handler);
    }

    [Test]
    public Task Refresh_ShouldDiscardPlatformDataFromAConcurrentUpdateOfThePreviousProfile()
        => RunAsync(async (client, issuer, db, _) =>
        {
            issuer.Accounts = [new Account("beatleader", "711")];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            issuer.Accounts = [new Account("beatleader", "712")];
            var link = await GetCallbackAsync(client, issuer, redirect: false, link: true);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var token = timeout.Token;
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var steam = SteamId.TryParse(Steam).Value;

            await db.Players.ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.LinkedAccounts.SteamId, steam)
                    .SetProperty(x => x.LinkedAccounts.SteamIdSource, PlayerLinkedAccounts.EPlatformSource.BeatLeader),
                token);
            var refresh = client.GetAsync(link.Headers.Location, token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, refresh, token);
            await transaction.CommitAsync(token);

            (await refresh).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var accounts = await db.Players
                .Select(x => x.LinkedAccounts)
                .SingleAsync(token);

            accounts.BeatLeaderId.ToString().Should().Be("712");
            accounts.SteamId.Should().BeNull();
            accounts.SteamIdSource.Should().Be(PlayerLinkedAccounts.EPlatformSource.Unknown);
        });

    [Test]
    public async Task Refresh_ShouldReplaceTheLinkedQuestIdForAVerifiedSteamProfile()
    {
        var questId = "711";
        using var lookup = new PlatformPlayerLookup();
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam,
            new { steamId = Steam, questId, oculusPCId = "" }));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            var player = await db.Players.SingleAsync();
            var previous = BeatLeaderNativeId.TryParse(questId).Value;

            questId = "712";
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);

            var current = BeatLeaderNativeId.TryParse(questId).Value;

            (await lookup.FindByPlatformAsync(db, previous, default)).Should().Be(player.Id);
            (await lookup.FindByPlatformAsync(db, current, default)).Should().BeNull();

            await queue.RunNextAsync();

            (await lookup.FindByPlatformAsync(db, previous, default)).Should().BeNull();
            (await lookup.FindByPlatformAsync(db, current, default)).Should().Be(player.Id);
            (await db.Players.SingleAsync()).LinkedAccounts.BeatLeaderId.Should()
                .Be(player.LinkedAccounts.BeatLeaderId);
        }, beatLeader: handler, lookup: lookup);
    }

    [Test]
    public async Task Refresh_ShouldReleaseRemovedBeatLeaderPlatformsAndRestoreTheScoreSaberFallback()
    {
        const string fallback = "1122334455667789";
        var links = new { steamId = Steam, questId = "711", oculusPCId = MetaPC };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", Steam), new Account("scoresaber", fallback)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            await queue.RunNextAsync();
            var player = await db.Players.SingleAsync();
            var quest = BeatLeaderNativeId.TryParse(links.questId).Value;
            var meta = MetaPCId.TryParse(links.oculusPCId).Value;

            (await db.FindByPlatformAsync(quest, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(meta, default)).Should().Be(player.Id);

            links = links with { questId = "", oculusPCId = "" };
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();

            (await db.FindByPlatformAsync(quest, default)).Should().BeNull();
            (await db.FindByPlatformAsync(meta, default)).Should().BeNull();
            var refreshed = await db.Players.SingleAsync();

            refreshed.LinkedAccounts.MetaPCId.ToString().Should().Be(fallback);
            refreshed.LinkedAccounts.MetaPCIdSource.Should().Be(PlayerLinkedAccounts.EPlatformSource.ScoreSaber);
        }, beatLeader: handler);
    }

    [Test]
    public async Task Refresh_ShouldReleasePlatformsFromThePreviousBeatLeaderAccount()
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = MetaPC };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", links.questId)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();

            var player = await db.Players.SingleAsync();
            var quest = BeatLeaderNativeId.TryParse(links.questId).Value;
            var steam = SteamId.TryParse(Steam).Value;
            var meta = MetaPCId.TryParse(MetaPC).Value;

            (await db.FindByPlatformAsync(quest, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(steam, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(meta, default)).Should().Be(player.Id);

            issuer.Accounts = [new Account("beatleader", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);

            var current = SteamId.TryParse(OtherSteam).Value;

            (await db.FindByPlatformAsync(current, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(quest, default)).Should().BeNull();
            (await db.FindByPlatformAsync(steam, default)).Should().BeNull();
            (await db.FindByPlatformAsync(meta, default)).Should().BeNull();
        }, beatLeader: handler);
    }

    [Test]
    public async Task SignIn_ShouldKeepTheFirstOwnerWhenTwoProfilesReportTheSameSteamId()
    {
        var questId = "711";
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam,
            new { steamId = Steam, questId, oculusPCId = "" }));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", questId)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var first = await db.Players.SingleAsync();

            await queue.RunNextAsync();

            questId = "712";
            issuer.Subject = "another-player";
            issuer.Accounts = [new Account("beatleader", questId)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var second = await db.Players.SingleAsync(x => x.Id != first.Id);

            await queue.RunNextAsync();

            var steam = SteamId.TryParse(Steam).Value;
            var quest = BeatLeaderNativeId.TryParse(questId).Value;

            (await db.FindByPlatformAsync(steam, default)).Should().Be(first.Id);
            (await db.FindByPlatformAsync(quest, default)).Should().Be(second.Id);
            handler.Requests.Should().Equal("/player/711", $"/player/{Steam}/scores", "/player/712");
        }, beatLeader: handler);
    }

    [Test]
    [Arguments("steam", OtherSteam, Steam)]
    [Arguments("oculus", "1122334455667789", MetaPC)]
    public async Task Profile_ShouldPreferBeatLeaderOverScoreSaberUnlessCubeCommunityChoseTheSameFallback(
        string platform, string fallback, string primary)
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = MetaPC };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", links.questId), new Account("scoresaber", fallback)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var player = await db.Players.SingleAsync();
            var fallbackId = PlatformAccountId.TryParse(fallback).Value;
            var preferredId = PlatformAccountId.TryParse(primary).Value;

            (await db.FindByPlatformAsync(fallbackId, default)).Should().Be(player.Id);
            await queue.RunNextAsync();
            var enriched = await db.Players.SingleAsync();

            enriched.LinkedAccounts.SteamId.ToString().Should().Be(Steam);
            enriched.LinkedAccounts.MetaPCId.ToString().Should().Be(MetaPC);
            (await db.FindByPlatformAsync(preferredId, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(fallbackId, default)).Should().Be(player.Id);

            issuer.GameAccount = new { platform, id = fallback };
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            await queue.RunNextAsync();
            var refreshed = await db.Players.SingleAsync();

            refreshed.LinkedAccounts.SteamId.ToString().Should().Be(platform == "steam" ? fallback : Steam);
            refreshed.LinkedAccounts.MetaPCId.ToString().Should().Be(platform == "oculus" ? fallback : MetaPC);
            (await db.FindByPlatformAsync(fallbackId, default)).Should().Be(player.Id);
            (await db.FindByPlatformAsync(preferredId, default)).Should().BeNull();
        }, beatLeader: handler);
    }

    [Test]
    public async Task SignIn_ShouldKeepTheExplicitSteamAccountWhenBeatLeaderPublishesScoresOnAnother()
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = MetaPC };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("steam", OtherSteam), new Account("beatleader", links.questId)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();

            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.SteamId.ToString().Should().Be(OtherSteam);
            player.LinkedAccounts.BeatLeaderId.ToString().Should().Be(links.questId);
            player.LinkedAccounts.MetaPCId.ToString().Should().Be(MetaPC);
            player.IsManager.Should().BeFalse();
            (await db.FindByPlatformAsync(SteamId.TryParse(Steam).Value, default)).Should().BeNull();
            handler.Requests.Should().Equal("/player/711");
        }, beatLeader: handler);
    }

    [Test]
    [Arguments(null)]
    [Arguments(OtherSteam)]
    public async Task SignIn_ShouldRetryBeatLeaderResolutionAfterAnOutage(string? direct)
    {
        var available = false;
        using var handler = new BeatLeaderHandler(() => available
            ? BeatLeaderProfileResponse.Create(Steam, new { steamId = Steam, questId = "711", oculusPCId = "" })
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = direct is null
                ? [new Account("beatleader", "711")]
                : [new Account("beatleader", "711"), new Account("steam", direct)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            (await db.Players.SingleAsync()).LinkedAccounts.BeatLeaderId.ToString().Should().Be("711");

            available = true;
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            var refreshed = await db.Players.SingleAsync();

            refreshed.LinkedAccounts.BeatLeaderId.ToString().Should().Be("711");
            refreshed.LinkedAccounts.SteamId.ToString().Should().Be(direct ?? Steam);
            if (direct is null)
                handler.Requests.Should()
                    .Equal("/player/711", "/player/711/scores", "/player/711", $"/player/{Steam}/scores");
            else
                handler.Requests.Should().Equal("/player/711", "/player/711/scores", "/player/711");
        }, beatLeader: handler);
    }

    [Test]
    public async Task SignIn_ShouldSkipBeatLeaderImportWhenAnotherPlayerOwnsTheSteamIdThroughScoreSaber()
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = "" };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", links.questId)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var first = await db.Players.SingleAsync();

            issuer.Subject = "another-player";
            issuer.Accounts = [new Account("scoresaber", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var second = await db.Players.SingleAsync(x => x.Id != first.Id);

            await queue.RunNextAsync();
            handler.Requests.Should().Equal($"/player/{links.questId}");
            (await db.Players.SingleAsync(x => x.Id == first.Id)).LinkedAccounts.Should().Be(first.LinkedAccounts);
            (await db.FindByPlatformAsync(SteamId.TryParse(Steam).Value, default)).Should().Be(second.Id);
        }, beatLeader: handler);
    }

    [Test]
    public async Task SignIn_ShouldKeepExistingOwnersWhenTwoPlayersShareABeatLeaderProfile()
    {
        var links = new { steamId = Steam, questId = "711", oculusPCId = "" };
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam, links));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var first = await db.Players.SingleAsync();

            issuer.Subject = "another-player";
            issuer.Accounts = [new Account("beatleader", "711")];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            var second = await db.Players.SingleAsync(x => x.Id != first.Id);

            await queue.RunNextAsync();
            await queue.RunNextAsync();
            (await db.Players.SingleAsync(x => x.Id == first.Id)).LinkedAccounts.BeatLeaderNativeId.Should().BeNull();
            (await db.Players.SingleAsync(x => x.Id == second.Id)).LinkedAccounts.Should().Be(second.LinkedAccounts);
            handler.Requests.Should().Equal($"/player/{Steam}", $"/player/{Steam}/scores", "/player/711");
        }, beatLeader: handler);
    }

    [Test]
    public async Task SignIn_ShouldDiscardPendingProfileWorkAfterTheVerifiedAccountChanges()
    {
        var profile = Steam;
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(profile));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", Steam)];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await db.Players.SingleAsync()).LinkedAccounts.SteamId.ToString().Should().Be(Steam);

            issuer.Accounts = [new Account("beatleader", OtherSteam)];
            (await SignInAsync(client, issuer, redirect: false, link: true)).StatusCode.Should()
                .Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.BeatLeaderId.ToString().Should().Be(OtherSteam);
            player.LinkedAccounts.SteamId.ToString().Should().Be(OtherSteam);
            player.Info.Country.Should().BeEmpty();
            handler.Requests.Should().NotContain($"/player/{Steam}/scores");

            profile = OtherSteam;
            await queue.RunNextAsync();
            (await db.Players.SingleAsync()).Info.Country.Should().Be("FR");
            handler.Requests.Should().ContainSingle(x => x == $"/player/{OtherSteam}/scores");
        }, beatLeader: handler);
    }

    [Test]
    public async Task SignIn_ShouldIgnoreAnUnrelatedBeatLeaderProfile()
    {
        using var handler = new BeatLeaderHandler(() => BeatLeaderProfileResponse.Create(Steam));

        await RunAsync(async (client, issuer, db, queue) =>
        {
            issuer.Accounts = [new Account("beatleader", "711")];
            (await SignInAsync(client, issuer, redirect: false)).StatusCode.Should().Be(HttpStatusCode.NoContent);
            await queue.RunNextAsync();
            var player = await db.Players.SingleAsync();

            player.LinkedAccounts.BeatLeaderId.ToString().Should().Be("711");
            player.LinkedAccounts.SteamId.Should().BeNull();
            player.Info.Country.Should().BeEmpty();
            handler.Requests.Should().Equal("/player/711");
        }, beatLeader: handler);
    }
}