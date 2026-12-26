using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static async Task<Context> PrepareMemberEditsAsync(PointCurveTestDatabase database,
        IServiceProvider provider)
    {
        await SeedMemberBenchmarkAsync(database);
        var db = database.Context;
        var context = await db.Contexts.Include(x => x.Points).SingleAsync();
        await using var scope = provider.CreateAsyncScope();
        var members = scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>();
        var players = scope.ServiceProvider.GetRequiredService<ServerDbContext>().ContextMembers
            .Select(x => x.PlayerId);

        await members.ExecuteAsync(context, players);
        await VerifyMemberBenchmarkAsync(db);

        return context;
    }

    // The edit returns after saving and scheduling. Include every queued job in the second measurement.
    private static async Task MeasureEditAsync(
        string label, CommandCounter commands, Func<Task> edit, Func<Task> drain, Func<Task> verify)
    {
        commands.Count = 0;
        var start = Stopwatch.GetTimestamp();

        await edit();
        var saved = Stopwatch.GetElapsedTime(start);
        var saveCommands = commands.Count;

        await drain();
        var elapsed = Stopwatch.GetElapsedTime(start);

        Console.WriteLine($"Edit {label}: save {saved.TotalMilliseconds:F3} ms ({saveCommands} commands), "
                          + $"total {elapsed.TotalMilliseconds:F3} ms ({commands.Count} commands)");
        await verify();
    }

    [Test]
    public async Task BenchmarkPointEdits()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var db = database.Context;
        var commands = new CommandCounter();
        var queue = new CurveQueue();
        await using var provider = Services(database, commands, heavyQueue: queue);
        var context = await PrepareMemberEditsAsync(database, provider);

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            await using var scope = provider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var scoring = services.GetRequiredService<ServerDbContext>();
            var members = services.GetRequiredService<MemberStatsPipeline>();
            var weighted = await scoring.Points.AsTracking().SingleAsync(x => x.Id != _point);
            var multiplier = iteration % 2 == 0 ? 0.9 : 0.95;

            // Weighting has no write endpoint. Save the setting and call the points-only refresh directly.
            await MeasureEditAsync($"Point totals {iteration}", commands, async () =>
            {
                weighted.WeightingSettings = weighted.WeightingSettings with { Multiplier = multiplier };
                await scoring.SaveChangesAsync();
            }, async () =>
            {
                var current = await scoring.Contexts.Include(x => x.Points).SingleAsync();

                await members.ExecuteAsync(current, scoring.ContextMembers.Select(x => x.PlayerId),
                    false);
            }, async () =>
            {
                var totals = await db.MemberPointStats.Where(x => x.PointId == weighted.Id).ToArrayAsync();

                totals.Should().HaveCount(5 * BenchmarkMembers);
                foreach (var total in totals)
                {
                    var passes = (1 + (total.PlayerId.Value - 1) % BenchmarkLevels) * MapsPerLevel
                                 / (total.CategoryId is null ? 1 : 4);
                    var expected = 120 * (1 - Math.Pow(multiplier, passes)) / (1 - multiplier);

                    total.PassCount.Should().Be(passes);
                    total.Points.Should().BeApproximately((float)expected, 0.001f);
                }
            });
        }

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            await using var scope = provider.CreateAsyncScope();
            var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
            var fraction = iteration % 2 == 0 ? 0.4 : 0.6;
            var request = new PointCurveRequests.PutCurve([
                new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(0.8, fraction),
                new PointCurveRequests.Sample(1, 1)
            ]);

            await MeasureEditAsync($"Map override {iteration}", commands, async () =>
            {
                var result = await curves.PutAsync(context.Id, _map, _point, request, CancellationToken.None);

                if (result.IsFailure) throw new InvalidOperationException(result.Error.ToString());
            }, queue.DrainAsync, async () =>
            {
                var raw = 100 + 25 * fraction;
                var scores = await db.PointGivingRankedScores
                    .Where(x => x.PointId == _point && x.RankedMapId == _map)
                    .ToArrayAsync();

                scores.Should().HaveCount(BenchmarkMembers).And.OnlyContain(x =>
                    x.IsSelected && x.Rank == 1 && (float)x.RawPoints == raw);
                var totals = await db.MemberPointStats.Where(x => x.PointId == _point && x.CategoryId == null)
                    .ToArrayAsync();

                totals.Should().HaveCount(BenchmarkMembers);
                foreach (var total in totals)
                    total.Points.Should().BeApproximately((float)(120 * (total.PassCount - 1) + raw), 0.001f);
            });
        }
    }

    [Test]
    public async Task BenchmarkPointCurveEdits()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        const int maps = 16;
        const int players = 32;
        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var db = database.Context;
        var commands = new CommandCounter();
        var queue = new CurveQueue();
        var scores = Enumerable.Range(0, players).Select(i => 900 - 10 * i).ToArray();

        await SeedIngestionAsync(database, maps, players);

        using var http = IngestionClient(maps, scores);
        await using var provider = Services(database, commands, http, queue);

        for (var player = 1; player <= players; player++)
        {
            await using var seed = provider.CreateAsyncScope();
            var history = seed.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

            await history.ImportBeatLeaderScoresAsync(new PlayerId(player), IngestionAccount(player), default);
        }

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            var ratio = iteration % 2 == 0 ? 0.5 : 0.25;

            await UpdateAsync($"Point settings {iteration}", ratio, new PointCurveRequests.Policy.EditableMapCurve(),
                async () =>
                {
                    (await db.RankedMapPointCurves.CountAsync()).Should().Be(0);
                    for (var i = 0; i < players; i++)
                        await VerifyIngestionAsync(db, new PlayerId(i + 1), maps, 100 + scores[i] * ratio / 10, i + 1);
                });
        }

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            var rewards = iteration % 2 == 0 ? new[] { 0.8, 0.6 } : new[] { 0.6, 0.4 };

            await UpdateAsync($"Derived curves {iteration}", 0.25,
                new PointCurveRequests.Policy.ScoreDerivedMapCurve(rewards),
                async () =>
                {
                    var overrides = await db.RankedMapPointCurves.ToArrayAsync();

                    overrides.Should().HaveCount(maps);
                    foreach (var curve in overrides)
                        curve.BenchmarkAccuracies.Should().Equal(0.9, 0.89, 0.88);

                    await VerifyIngestionAsync(db, new PlayerId(1), maps, 125);
                    await VerifyIngestionAsync(db, new PlayerId(2), maps, 100 + 25 * rewards[0], 2);
                    await VerifyIngestionAsync(db, new PlayerId(3), maps, 100 + 25 * rewards[1], 3);
                });
        }

        async Task UpdateAsync(string label, double ratio, PointCurveRequests.Policy policy, Func<Task> verify)
        {
            await using var scope = provider.CreateAsyncScope();
            var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
            var request = new PointCurveRequests.UpdateSettings(
                [new PointCurveRequests.Sample(0, 100), new PointCurveRequests.Sample(32, 100)],
                [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, 1)], ratio, policy);

            await MeasureEditAsync(label, commands, async () =>
            {
                var result = await curves.UpdateSettingsAsync(new GuildId(2), _point, request, CancellationToken.None);

                if (result.IsFailure) throw new InvalidOperationException(result.Error.ToString());
            }, queue.DrainAsync, verify);
        }
    }
}