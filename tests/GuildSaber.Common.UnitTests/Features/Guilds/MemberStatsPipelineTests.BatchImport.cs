using System.Data.Common;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Color = System.Drawing.Color;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    [Arguments(16)]
    [Arguments(129)]
    public async Task HistoryImport_ShouldRankPagesAndKeepRepeatedPlaysInOrder(int maps)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var linked = BeatLeaderId.TryParse("76561198126131670").Value;
        var player = new PlayerId(1);

        await PointCurveTestDatabase.AddMapsAsync(db, maps);
        await db.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked));
        db.Achievements.Add(new DiffStarAchievement(default, new ContextId(2),
            new AchievementInfo("Pass XP", Color.White),
            default, default, DifficultyStar.TryCreate(10).Value, (uint)maps) { PerPassXp = Xp.TryCreate(5).Value });
        await db.SaveChangesAsync();

        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var data = Enumerable.Range(1, maps)
            .Select(i => PlayerScore(linked, BLLeaderboardId.TryCreate($"map{i}").Value, now.AddMinutes(i), i, 800, 1))
            .ToList();

        data.Add(data[0] with { MaxCombo = 5 });
        data.Add(PlayerScore(linked, data[0].LeaderboardId, now.AddHours(1), maps + 1, 900, 2));
        var page = 0;
        var pages = data.Chunk(100).ToArray();
        using var http = new HttpClient(new ScoreHandler((uri, _) => Task.FromResult(
            uri.Host == "cdn.scorestats.beatleader.com" ? ScoreStatisticsResponse()
            : ++page > pages.Length ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    metadata = new { itemsPerPage = 100, page, total = data.Count }, data = pages[page - 1]
                })
            }))) { BaseAddress = new Uri("https://beatleader.test/") };
        var commands = new CommandCounter();
        await using var provider = Services(database, commands, http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await pipeline.ImportBeatLeaderScoresAsync(player, linked, default);

        (await db.Scores.CountAsync()).Should().Be(maps + 1);
        var firstId = data[0].Id;

        (await db.BeatLeaderScores.SingleAsync(x => x.BeatLeaderScoreId == firstId)).MaxCombo.Should().Be(5);
        var selected = await db.PointGivingRankedScores.Where(x => x.IsSelected).ToArrayAsync();

        selected.Should().HaveCount(maps).And.OnlyContain(x => x.Rank == 1);
        ((float)selected.Single(x => x.RankedMapId == _map).RawPoints).Should().Be(122.5f);
        (await db.MemberPointStats.SingleAsync()).PassCount.Should().Be(maps);
        (await db.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
        (await db.ContextMembers.SingleAsync()).Xp.Should().Be(Xp.TryCreate(maps * 5).Value);
        commands.Count.Should().BeLessThan(80, "each batch should share reads, locks and updates across maps");
    }

    [Test]
    public async Task HistoryImport_ShouldReweightEarlierPlayersAcrossCurveBatches()
    {
        const int maps = 17;
        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var commands = new CommandCounter();
        var queue = new CurveQueue();

        await SeedIngestionAsync(database, maps, 2, true);

        using var http = IngestionClient(maps, 700, 900);
        await using var provider = Services(database, commands, http, queue);

        for (var player = 1; player <= 2; player++)
        {
            await using var scope = provider.CreateAsyncScope();
            var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

            await history.ImportBeatLeaderScoresAsync(new PlayerId(player), IngestionAccount(player), default);
            await queue.DrainAsync();
        }

        (await database.Context.RankedMapPointCurves.CountAsync()).Should().Be(maps);
        await VerifyIngestionAsync(database.Context, new PlayerId(1), maps, 120, 2);
        await VerifyIngestionAsync(database.Context, new PlayerId(2), maps, 125);
        commands.Count.Should().BeLessThan(220, "leader changes should be applied to multiple maps at a time");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CurveBatch_ShouldRecoverFromFailureDuringPublicationOrReranking(bool publishing)
    {
        const int maps = 3;
        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var failure = new FailCurveBatch(publishing);
        var queue = new CurveQueue();

        await SeedIngestionAsync(database, maps, 1, true);

        using var http = IngestionClient(maps, 700);
        await using var provider = Services(database, failure, http, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
        var player = new PlayerId(1);

        await history.ImportBeatLeaderScoresAsync(player, IngestionAccount(1), default);
        failure.Armed = true;
        await queue.DrainAsync();

        failure.Armed.Should().BeFalse();
        (await database.Context.RankedMapPointCurves.CountAsync()).Should().Be(maps);
        await VerifyIngestionAsync(database.Context, player, maps, 125);
    }

    [Test]
    public async Task CurveBatch_ShouldUpdateOtherMapsWhenOneCurveCannotBePublished()
    {
        const int maps = 3;
        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var queue = new CurveQueue();

        await SeedIngestionAsync(database, maps, 2, true);
        await AddSecondMapPlayAsync(database);

        using var http = IngestionClient(maps, 700);
        await using var provider = Services(database, new FailCurvePublication(new RankedMapId(2)), http, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), default);
        await queue.Invoking(q => q.DrainAsync()).Should().ThrowAsync<AggregateException>();

        var db = database.Context;
        var published = await db.RankedMapPointCurves
            .Select(x => x.RankedMapId)
            .ToArrayAsync();
        var scores = await db.PointGivingRankedScores
            .Where(x => x.PointId == _point && x.PlayerId == new PlayerId(1))
            .ToDictionaryAsync(x => x.RankedMapId, x => x.RawPoints);

        published.Should().BeEquivalentTo(new[] { _map, new RankedMapId(3) });
        ((float)scores[_map]).Should().Be(125);
        ((float)scores[new RankedMapId(3)]).Should().Be(125);
        ((float)scores[new RankedMapId(2)]).Should().Be(117.5f);

        // The retry ranked another member's play before publication failed. Its pass is already committed.
        var player = new PlayerId(2);
        var member = await db.ContextMembers.SingleAsync(x => x.PlayerId == player);
        var total = await db.MemberPointStats
            .SingleAsync(x => x.PlayerId == player && x.PointId == _point && x.CategoryId == null);

        member.Xp.Should().Be(Xp.TryCreate(10).Value);
        total.PassCount.Should().Be(1);
        total.Points.Should().Be(120);
        (await db.PointGivingRankedScores.SingleAsync(x => x.PlayerId == player)).Rank.Should().Be(1);
    }

    [Test]
    public async Task HistoryImport_ShouldFinishOtherCurveBatchesAndRefreshMembersWhenInlinePublicationFails()
    {
        const int maps = 17;
        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var db = database.Context;
        var queue = new HeavyBackgroundTaskQueue(1);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await SeedIngestionAsync(database, maps, 1, true);

        using var http = IngestionClient(maps, 700);
        await using var provider = Services(database, new FailCurvePublication(), http, queue);
        using var worker = new HeavyQueueProcessingService(queue, NullLogger<HeavyQueueProcessingService>.Instance);

        await queue.QueueBackgroundWorkItemAsync(async token =>
        {
            try
            {
                await using var scope = provider.CreateAsyncScope();
                var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

                await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), token);
                completed.SetResult();
            }
            catch (Exception error)
            {
                completed.SetException(error);
            }
        });
        await worker.StartAsync(CancellationToken.None);

        try
        {
            await completed.Task.Invoking(t => t.WaitAsync(TimeSpan.FromSeconds(60)))
                .Should().ThrowAsync<AggregateException>();
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        (await db.RankedMapPointCurves.CountAsync()).Should().Be(maps - 1);
        (await db.ContextMembers.SingleAsync()).Xp.Should().Be(Xp.TryCreate(maps * 10).Value);
        (await db.MemberPointStats.ToArrayAsync()).Should().HaveCount(2).And.OnlyContain(x => x.PassCount == maps);
    }

    private sealed class FailCurvePublication(RankedMapId? map = null) : DbCommandInterceptor
    {
        private object? _failedMap = map?.Value;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO \"RankedMapPointCurves\"", StringComparison.Ordinal)
                && Equals(command.Parameters[0].Value, _failedMap ??= command.Parameters[0].Value))
                throw new InvalidOperationException("Simulated persistent publication failure.");

            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailCurveBatch(bool publishing) : DbCommandInterceptor
    {
        private int _writes;
        public bool Armed { get; set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            // The second write rolls back the first curve too. A rank update fails after publication commits.
            if (Armed && (publishing
                    ? command.CommandText.Contains("INSERT INTO \"RankedMapPointCurves\"", StringComparison.Ordinal)
                      && ++_writes == 2
                    : command.CommandText.Contains("DENSE_RANK()", StringComparison.Ordinal)))
            {
                Armed = false;
                throw new InvalidOperationException("Simulated curve batch failure.");
            }

            return ValueTask.FromResult(result);
        }
    }
}