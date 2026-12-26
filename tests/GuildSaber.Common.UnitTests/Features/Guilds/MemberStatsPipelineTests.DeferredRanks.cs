using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Workers;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DeferredHistory_ShouldAdmitAnotherPlayerButBlockTheSamePlayerAndRankUpdates(bool drain)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync(true);

        await SeedIngestionAsync(database, 1, 2);

        using var http = IngestionClient(1, 800, 900);
        await using var provider = Services(database, new StatsQueries(), http, deferHistoryRanks: true);
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var db = database.Context;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        await using var blocker = await db.Database.BeginTransactionAsync(token);

        // Hold player 1's scoring locks while player 2 finishes on the same map.
        await RankedScoreUpdateRankPipeline.LockPlayerAndMapsAsync(new PlayerId(1), [_map], db, true, token);
        await ImportAsync(2);
        (await db.PendingMapRanks.SingleAsync(token)).RankedMapId.Should().Be(_map);
        await VerifyIngestionAsync(db, new PlayerId(2), 1, 122.5, 0);

        await using var consumer = database.CreateContext();
        var waiting = drain ? PendingMapRankPipeline.DrainAsync(consumer, token) : ImportAsync(1);

        try
        {
            await PostgresTestServer.WaitForBlockedCommandAsync(db, waiting, token);
            waiting.IsCompleted.Should().BeFalse();
        }
        finally
        {
            await blocker.RollbackAsync(CancellationToken.None);
            await waiting;
        }

        if (!drain)
        {
            // Both players and both points share one pending map.
            (await db.PendingMapRanks.CountAsync(token)).Should().Be(1);
            await PendingMapRankPipeline.DrainAsync(consumer, token);
            await VerifyIngestionAsync(db, new PlayerId(1), 1, 120, 2);
        }

        (await db.PendingMapRanks.AnyAsync(token)).Should().BeFalse();
        await VerifyIngestionAsync(db, new PlayerId(2), 1, 122.5);

        async Task ImportAsync(int id)
        {
            await using var scope = scopes.CreateAsyncScope();
            var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

            await history.ImportBeatLeaderScoresAsync(new PlayerId(id), IngestionAccount(id), token);
        }
    }

    [Test]
    public async Task DeferredHistory_ShouldRetainPendingMapsForANewWorkerAfterRankFailure()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync(true);

        await SeedIngestionAsync(database, 65, 1);
        var db = database.Context;
        var player = new PlayerId(1);
        var failure = new FailCurveBatch(false);

        using var http = IngestionClient(65, 800);

        await using (var provider = Services(database, failure, http, deferHistoryRanks: true))
        {
            await using var scope = provider.CreateAsyncScope();
            var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
            await using var worker = database.CreateContext(failure);

            await history.ImportBeatLeaderScoresAsync(player, IngestionAccount(1), default);
            failure.Armed = true;
            await worker.Invoking(x => PendingMapRankPipeline.DrainAsync(x, default))
                .Should().ThrowAsync<InvalidOperationException>();
            failure.Armed.Should().BeFalse();
        }

        // The first batch failed. The remaining map still finished for both point systems.
        (await db.PendingMapRanks.CountAsync()).Should().Be(64);
        (await db.PointGivingRankedScores.CountAsync(x => x.Rank == 1)).Should().Be(2);

        // A deployment returning to inline scoring must still recover outstanding work at startup.
        await using var restarted = Services(database, new StatsQueries());
        using var recovery = ActivatorUtilities.CreateInstance<PendingMapRankWorker>(restarted);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        await recovery.StartAsync(timeout.Token);
        try
        {
            while (await db.PendingMapRanks.AnyAsync(timeout.Token))
                await Task.Delay(20, timeout.Token);
        }
        finally
        {
            await recovery.StopAsync(CancellationToken.None);
        }

        (await db.PendingMapRanks.AnyAsync(timeout.Token)).Should().BeFalse();
        await VerifyIngestionAsync(db, player, 65, 120);
    }

    [Test]
    public async Task DeferredHistory_ShouldRankLiveScoresImmediatelyAndSkipUnchangedReplays()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync(true);

        await SeedIngestionAsync(database, 1, 2);

        using var http = IngestionClient(1, 800);
        await using var provider = Services(database, new StatsQueries(), http, deferHistoryRanks: true);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
        var live = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var db = database.Context;
        var first = new PlayerId(1);
        var second = new PlayerId(2);

        await history.ImportBeatLeaderScoresAsync(first, IngestionAccount(1), default);
        await VerifyIngestionAsync(db, first, 1, 120, 0);

        await live.ImportLiveAsync(new BeatLeaderScore
        {
            PlayerId = second, BeatLeaderScoreId = BeatLeaderScoreId.TryCreate(2).Value,
            SongDifficultyId = new SongDifficultyId(1), SetAt = _ingestionTime.AddSeconds(1),
            Statistics = (await db.BeatLeaderScores.SingleAsync()).Statistics,
            BaseScore = BaseScore.TryCreate(900).Value, Modifiers = default, BadCuts = 0, MissedNotes = 0,
            IsFullCombo = false, MaxCombo = 1
        }, IngestionAccount(2).PlatformAccountId, default);

        await VerifyIngestionAsync(db, first, 1, 120, 2);
        await VerifyIngestionAsync(db, second, 1, 122.5);

        await PendingMapRankPipeline.DrainAsync(db, default);
        await history.ImportBeatLeaderScoresAsync(first, IngestionAccount(1), default);

        (await db.PendingMapRanks.AnyAsync()).Should().BeFalse();
        await VerifyIngestionAsync(db, first, 1, 120, 2);
    }
}