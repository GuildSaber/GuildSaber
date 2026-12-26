using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    // One API-side producer issues a distinct curve per map, with no delay between writes.
    // Use the production worker and capacity so waiting for queue space counts toward submission time.
    private static async Task MeasureScaleCurveBurstAsync(PointCurveTestDatabase database)
    {
        var weighted = await database.Context.Points.SingleAsync(x => x.Id != _point);
        var context = new ContextId(2);
        var queue = new HeavyBackgroundTaskQueue(10);
        var stats = new StatsQueries();
        var errors = new CurveWorkerErrors();

        await using var provider = Services(database, stats, heavyQueue: queue);
        using var worker = new HeavyQueueProcessingService(queue, errors);

        await worker.StartAsync(CancellationToken.None);

        try
        {
            var elapsed = new double[ScaleMaps];
            var timer = Stopwatch.StartNew();

            for (var id = 1; id <= ScaleMaps; id++)
            {
                var start = Stopwatch.GetTimestamp();
                await using var scope = provider.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<PointCurveService>();
                var request = new PointCurveRequests.PutCurve([
                    new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(0.9, BurstReward(id)),
                    new PointCurveRequests.Sample(1, 1)
                ]);
                var result = await service.PutAsync(context, new RankedMapId(id), weighted.Id, request, default);

                if (result.IsFailure) throw new InvalidOperationException(result.Error.ToString());
                elapsed[id - 1] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (id is 10 or 100 || id % 1_000 == 0)
                    Console.WriteLine($"Scale individual curves returned {id} at {timer.Elapsed}");
            }

            var submitted = timer.Elapsed;
            var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            await queue.QueueBackgroundWorkItemAsync(_ =>
            {
                drained.SetResult();
                return ValueTask.CompletedTask;
            });
            await drained.Task;
            timer.Stop();
            Array.Sort(elapsed);
            var median = (elapsed[ScaleMaps / 2 - 1] + elapsed[ScaleMaps / 2]) / 2;

            Console.WriteLine($"Scale {ScaleMaps} individual curves: last return {submitted}, total {timer.Elapsed}, "
                              + $"median {median:F1} ms, p95 {elapsed[ScaleMaps * 95 / 100 - 1]:F1} ms, "
                              + $"max {elapsed[^1]:F1} ms, {stats.PointStatUpdates} member stats batches");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        if (errors.Failures.Count > 0) throw new AggregateException(errors.Failures);
        await VerifyScaleCurveBurstAsync(database.Context);
    }

    private static double BurstReward(int map) => 0.45 + map / 100_000d;

    private static async Task VerifyScaleCurveBurstAsync(ServerDbContext db)
    {
        var weighted = await db.Points.SingleAsync(x => x.Id != _point);
        var curves = await db.RankedMapPointCurves.Where(x => x.PointId == weighted.Id).ToArrayAsync();

        curves.Should().HaveCount(ScaleMaps);
        foreach (var curve in curves)
            curve.Curve.Points[1].Y.Should().Be(BurstReward((int)curve.RankedMapId.Value));

        // Validate every selected score and independently compute the weighted leaderboard totals.
        var passes = await db.Database.SqlQuery<int>($"""
                                                      SELECT COUNT(*)::int AS "Value" FROM "RankedScores" r
                                                      JOIN "Scores" s ON s."Id" = r."ScoreId"
                                                      WHERE r."PointId" = {weighted.Id.Value} AND r."IsSelected" AND r."Rank" > 0
                                                      AND ABS(r."RawPoints" - (100 + 25 * (s."BaseScore" / 900.0) * (0.45 + r."RankedMapId" / 100000.0))) < 0.0001
                                                      """).SingleAsync();

        passes.Should().Be(1_000_404);

        var totals = await db.MemberPointStats
            .Where(x => x.PointId == weighted.Id && x.CategoryId == null)
            .ToDictionaryAsync(x => x.PlayerId);

        totals.Should().HaveCount(ScaleMembers + 2);
        foreach (var player in Enumerable.Range(1, ScaleMembers + 2))
        {
            var maps = player <= ScaleMembers
                ? Enumerable.Range(0, ScalePasses(player)).Select(k => ScaleMapId(player, k))
                : Enumerable.Range(0, 200).Select(k => HistoryDifficulty(5 * k) + (player == ScaleMembers + 2 ? 8 : 0));

            if (player == ScaleMembers + 1) maps = maps.Concat(Enumerable.Range(23, 4));

            var score = player <= ScaleMembers ? 650 + 10 * (player % 25) : 900;
            var points = maps
                .Select(map => (float)(100 + 25 * (score / 900d) * BurstReward(map)))
                .OrderDescending()
                .ToArray();
            var expected = points.Select((raw, i) => raw * Math.Pow(0.95, i)).Sum();
            var total = totals[new PlayerId(player)];

            total.PassCount.Should().Be(points.Length);
            total.Points.Should().BeApproximately((float)expected, 0.005f);
        }
    }

    // The production worker logs failed items and keeps draining the queue.
    private sealed class CurveWorkerErrors : ILogger<HeavyQueueProcessingService>
    {
        public List<Exception> Failures { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Failures.Add(exception ?? new Exception(formatter(state, null)));
        }
    }
}