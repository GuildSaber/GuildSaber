using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static async Task MeasureScaleRebuildAsync(PointCurveTestDatabase database)
    {
        var commands = new CommandCounter();
        await using var provider = Services(database, commands);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ServerDbContext>();
        var context = await db.Contexts.Include(x => x.Points).SingleAsync();
        var pipeline = services.GetRequiredService<MemberStatsPipeline>();

        commands.Count = 0;
        var start = Stopwatch.GetTimestamp();

        await pipeline.ExecuteAsync(context, db.ContextMembers.Select(x => x.PlayerId));
        Console.WriteLine(
            $"Scale full rebuild: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms ({commands.Count} commands)");
        await VerifyScalePointsAsync(db);
        await VerifyScaleAchievementsAsync(db);
    }

    private static async Task MeasureScalePointsAsync(PointCurveTestDatabase database)
    {
        var commands = new CommandCounter();
        var queue = new CurveQueue();
        await using var provider = Services(database, commands, heavyQueue: queue);

        foreach (var multiplier in new[] { 0.9, WeightingSettings.Default.Multiplier })
        {
            await using var scope = provider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ServerDbContext>();
            var pipeline = services.GetRequiredService<MemberStatsPipeline>();
            var point = await db.Points.AsTracking().SingleAsync(x => x.Id != _point);

            await MeasureEditAsync($"Scale reweight {multiplier}", commands, async () =>
            {
                point.WeightingSettings = point.WeightingSettings with { Multiplier = multiplier };
                await db.SaveChangesAsync();
            }, async () =>
            {
                var current = await db.Contexts.Include(x => x.Points).SingleAsync();

                await pipeline.ExecuteAsync(current, db.ContextMembers.Select(x => x.PlayerId), false);
            }, () => VerifyScalePointsAsync(db, multiplier));
        }

        foreach (var id in new[] { 2, 1 })
        foreach (var remove in new[] { false, true })
        {
            await using var scope = provider.CreateAsyncScope();
            var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
            var mapId = new RankedMapId(id);
            var contextId = new ContextId(2);
            var request = new PointCurveRequests.PutCurve([
                new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(0.9, 0.45),
                new PointCurveRequests.Sample(1, 1)
            ]);
            var label = remove ? "delete" : "set";

            await MeasureEditAsync($"Scale {label} curve on map {id}", commands, async () =>
            {
                var result = remove
                    ? await curves.DeleteAsync(contextId, mapId, _point, CancellationToken.None)
                    : await curves.PutAsync(contextId, mapId, _point, request, CancellationToken.None);

                if (result.IsFailure) throw new InvalidOperationException(result.Error.ToString());
            }, queue.DrainAsync, () => VerifyScalePointsAsync(database.Context, overriddenMap: remove ? null : id));
        }
    }

    private static async Task MeasureScaleSettingsAsync(PointCurveTestDatabase database, bool derive)
    {
        const double ratio = 0.5;
        var db = database.Context;
        var commands = new CommandCounter();
        var queue = new CurveQueue();
        await using var provider = Services(database, commands, heavyQueue: queue);
        await using var scope = provider.CreateAsyncScope();
        var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
        var label = derive ? "derive curves" : "accuracy bonus";
        var request = new PointCurveRequests.UpdateSettings(
            [new PointCurveRequests.Sample(0, 100), new PointCurveRequests.Sample(32, 100)],
            [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, 1)], ratio,
            derive
                ? new PointCurveRequests.Policy.ScoreDerivedMapCurve([0.8, 0.6])
                : new PointCurveRequests.Policy.EditableMapCurve());

        await MeasureEditAsync($"Scale {label} across {ScaleMaps} maps", commands, async () =>
        {
            var result = await curves.UpdateSettingsAsync(new GuildId(2), _point, request, CancellationToken.None);

            if (result.IsFailure) throw new InvalidOperationException(result.Error.ToString());
        }, queue.DrainAsync, () => VerifyScaleSettingsAsync(db, derive, ratio));
    }

    private static async Task VerifyScaleSettingsAsync(ServerDbContext db, bool derive, double ratio)
    {
        (await db.RankedMapPointCurves.CountAsync(x => x.PointId == _point)).Should().Be(derive ? ScaleMaps : 0);

        var totals = await db.MemberPointStats
            .Where(x => x.PointId == _point && x.CategoryId == null && x.PlayerId > new PlayerId(ScaleMembers))
            .ToDictionaryAsync(x => x.PlayerId);
        var leaderReward = derive ? 150 : 145;

        totals.Should().HaveCount(2);
        totals[new PlayerId(ScaleMembers + 1)].Points.Should().Be(204 * leaderReward);
        totals[new PlayerId(ScaleMembers + 2)].Points.Should().Be(200 * leaderReward);
        if (!derive)
        {
            await VerifyScalePointsAsync(db, ratio: ratio);
            return;
        }

        var selected = db.PointGivingRankedScores.Where(x => x.PointId == _point && x.IsSelected);
        var leaders = selected.Where(x => x.Rank == 1);

        (await leaders.Select(x => x.RankedMapId).Distinct().CountAsync()).Should().Be(ScaleMaps);
        (await leaders.AnyAsync(x => x.RawPoints != 150)).Should().BeFalse();
        await VerifyUnweightedTotalsAsync(db, 1_000_404);
    }

    private static async Task VerifyUnweightedTotalsAsync(ServerDbContext db, int expectedPasses)
    {
        var totals = await db.MemberPointStats
            .Where(x => x.PointId == _point && x.CategoryId == null)
            .ToDictionaryAsync(x => x.PlayerId);
        var results = await db.PointGivingRankedScores
            .Where(x => x.PointId == _point && x.IsSelected)
            .GroupBy(x => x.PlayerId)
            .Select(group => new
            {
                Player = group.Key,
                Rewards = EF.Functions.ArrayAgg(group.Select(x => (float)x.RawPoints))
            })
            .ToArrayAsync();

        results.Should().HaveCount(totals.Count);
        results.Sum(x => x.Rewards.Length).Should().Be(expectedPasses);
        foreach (var row in results)
        {
            // Sum(float) uses a double internally. Reproduce the real accumulator in descending reward order.
            var expected = row.Rewards.OrderDescending().Aggregate(0f, (sum, reward) => sum + reward);

            totals[row.Player].PassCount.Should().Be(row.Rewards.Length);
            totals[row.Player].Points.Should().Be(expected);
        }
    }

    private static async Task VerifyScalePointsAsync(
        ServerDbContext db, double? multiplier = null, int? overriddenMap = null, int? excludedMap = null,
        double ratio = 0.25)
    {
        var categories = await LoadScaleCategoriesAsync(db);
        var totals = (await db.MemberPointStats
            .Where(x => x.PlayerId <= new PlayerId(ScaleMembers))
            .ToArrayAsync()).ToLookup(x => x.PlayerId);
        var weight = multiplier ?? WeightingSettings.Default.Multiplier;

        totals.Should().HaveCount(ScaleMembers);
        for (var player = 1; player <= ScaleMembers; player++)
        {
            var passes = new int[5];
            var affected = new bool[5];
            var count = ScalePasses(player);

            for (var k = 0; k < count; k++)
            {
                var map = ScaleMapId(player, k);

                if (map == excludedMap) continue;
                var category = (map - 1) % 4;

                passes[category]++;
                passes[4]++;
                if (map == overriddenMap) affected[category] = affected[4] = true;
            }

            var stats = totals[new PlayerId(player)];

            stats.Should().HaveCount(10);
            foreach (var stat in stats)
            {
                var index = stat.CategoryId is { } category ? Array.IndexOf(categories, category) : 4;
                var n = passes[index];
                var score = 650 + 10 * (player % 25);
                var expected = stat.PointId == _point
                    ? (100 + score * ratio / 10) * n - (affected[index] ? score * ratio / 20 : 0)
                    : (100 + score / 40d) * (1 - Math.Pow(weight, n)) / (1 - weight);

                if (stat.PassCount != n || Math.Abs(stat.Points - expected) > 0.005)
                    throw new InvalidOperationException(
                        $"Unexpected totals for {player}, {stat.PointId}, category {index}: {stat.Points} vs {expected} for {n} passes.");
            }
        }
    }
}