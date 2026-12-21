using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Debug.Http;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Players;

public class PlayerIdentityTests
{
    [Test]
    public async Task ManualBeatLeaderImport_ShouldRequireABeatLeaderAccount()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var player = await db.Players
            .AsTracking()
            .SingleAsync();
        var steamId = SteamId.TryCreate(76561198126131670).Value;
        var scoreSaberId = ScoreSaberId.TryCreate(steamId).Value;

        player.LinkedAccounts = player.LinkedAccounts with
        {
            SteamId = steamId,
            ScoreSaberId = scoreSaberId
        };
        await db.SaveChangesAsync();

        (await db.FindByPlatformAsync(steamId, default)).Should().Be(player.Id);
        var profile = await db.Players
            .Select(x => x.Map())
            .SingleAsync();

        profile.PlayerLinkedAccounts.BeatLeaderId.Should().BeNull();
        profile.PlayerLinkedAccounts.ScoreSaberId.Should().Be(scoreSaberId);

        await using var services = new ServiceCollection().BuildServiceProvider();
        var result = await DebugEndpoints.EnqueueBeatLeaderPlayerScoresImportAsync(player.Id, db,
            new BackgroundTaskQueue(1), services.GetRequiredService<IServiceScopeFactory>(), default);

        result.Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(422);
    }

    [Test]
    public async Task PlayerProfile_ShouldExposeTheNativeAndPublicScoreSaberIdsIndependently()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(9151344419390780414).Value;
        var steam = SteamId.TryCreate(76561198126131670).Value;

        await db.Players.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native)
            .SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)steam));

        var profile = await db.Players
            .Select(x => x.Map())
            .SingleAsync();
        var json = JsonSerializer.SerializeToElement(profile.PlayerLinkedAccounts, JsonSerializerOptions.Web);

        json.GetProperty("scoreSaberNativeId").GetString().Should().Be(native.ToString());
        json.GetProperty("scoreSaberId").GetString().Should().Be(steam.ToString());
    }

    [Test]
    public async Task PlatformLookup_ShouldResolveSteamAndNativeBeatLeaderIdsForTheSamePlayer()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var player = await db.Players
            .AsTracking()
            .SingleAsync();
        var steamId = SteamId.TryCreate(76561198126131670).Value;
        var nativeId = BeatLeaderNativeId.TryCreate(711).Value;

        player.LinkedAccounts = player.LinkedAccounts with
        {
            SteamId = steamId,
            BeatLeaderId = nativeId,
            BeatLeaderNativeId = nativeId
        };
        await db.SaveChangesAsync();

        (await db.FindByPlatformAsync(steamId, default)).Should().Be(player.Id);
        (await db.FindByPlatformAsync(nativeId, default)).Should().Be(player.Id);
        var accounts = await db.Players
            .Select(x => x.Map().PlayerLinkedAccounts)
            .SingleAsync();
        var json = JsonSerializer.SerializeToElement(accounts, JsonSerializerOptions.Web);

        json.GetProperty("beatLeaderId").GetString().Should().Be(nativeId.ToString());
        json.GetProperty("steamId").GetString().Should().Be(steamId.ToString());
        json.GetProperty("beatLeaderNativeId").GetString().Should().Be(nativeId.ToString());
    }

    [Test]
    public async Task PlatformLookup_ShouldResolveBothLeaderboardIdsWithoutSeparatePlatformFields()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var owner = await db.Players
            .AsTracking()
            .SingleAsync();
        var steamId = SteamId.TryCreate(76561198126131670).Value;
        var metaId = MetaPCId.TryCreate(1122334455667788).Value;

        owner.LinkedAccounts = owner.LinkedAccounts with
        {
            BeatLeaderId = steamId,
            ScoreSaberId = metaId
        };
        await db.SaveChangesAsync();

        (await db.FindByPlatformAsync(steamId, default)).Should().Be(owner.Id);
        (await db.FindByPlatformAsync(metaId, default)).Should().Be(owner.Id);
    }
}