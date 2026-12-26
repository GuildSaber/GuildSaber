using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private sealed class CurveQueue : IHeavyBackgroundTaskQueue, IBackgroundTaskQueue
    {
        private readonly Queue<Func<CancellationToken, ValueTask>> _pending = new();

        public int Executed { get; private set; }

        ValueTask IBackgroundTaskQueue.QueueBackgroundWorkItemAsync(Func<CancellationToken, ValueTask> workItem)
            => QueueBackgroundWorkItemAsync(workItem);

        public ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem, CancellationToken token = default)
        {
            _pending.Enqueue(workItem);

            return ValueTask.CompletedTask;
        }

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken cancellationToken)
            => ValueTask.FromResult(_pending.Dequeue());

        public async Task DrainAsync()
        {
            while (_pending.TryDequeue(out var work))
            {
                await work(CancellationToken.None);
                Executed++;
            }
        }
    }

    [Test]
    public async Task BenchmarkHistoryWithCurveRefresh()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        const int count = 64;
        const int players = 3;

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            await using var database = await PointCurveTestDatabase.CreateAsync(pooling: true);
            var db = database.Context;
            var commands = new CommandCounter();
            var queue = new CurveQueue();

            await SeedIngestionAsync(database, count, players, deriveCurves: true);

            using var http = IngestionClient(count, 700, 800, 900);
            await using var provider = Services(database, commands, http, queue);
            var timer = Stopwatch.StartNew();

            for (var player = 1; player <= players; player++)
            {
                await using var scope = provider.CreateAsyncScope();
                var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

                await history.ImportBeatLeaderScoresAsync(new PlayerId(player), IngestionAccount(player), default);
                // Each new leader must rerank the previous histories before the next import.
                await queue.DrainAsync();
            }

            timer.Stop();
            var curves = await db.RankedMapPointCurves.ToArrayAsync();

            curves.Should().HaveCount(count).And.OnlyContain(x => x.PointId == _point);
            foreach (var curve in curves)
                curve.BenchmarkAccuracies.Should().Equal(0.9, 0.8, 0.7);

            await VerifyIngestionAsync(db, new PlayerId(1), count, 115, rank: 3);
            await VerifyIngestionAsync(db, new PlayerId(2), count, 120, rank: 2);
            await VerifyIngestionAsync(db, new PlayerId(3), count, 125);
            Console.WriteLine($"Ingestion {iteration} history+curves ({players} x {count}): "
                              + $"{timer.Elapsed.TotalMilliseconds:F1} ms, {commands.Count} commands");
        }
    }
}
