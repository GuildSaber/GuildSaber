using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task CurveBatch_ShouldIncludeTiedAndRunnerUpBenchmarksFromPlaysItRanksForTheFirstTime()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var queue = new CurveQueue();
        var player = new PlayerId(2);

        await SeedIngestionAsync(database, 2, 2, true);
        // Player 2 has saved both plays but has not started ranking them.
        await database.AddScoreAsync(3, 900, playerId: 2);
        await AddSecondMapPlayAsync(database);

        using var http = IngestionClient(2, 900);
        await using var provider = Services(database, new StatsQueries(), http, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), default);
        (await db.RankedScores.AnyAsync(x => x.PlayerId == player)).Should().BeFalse();
        await queue.DrainAsync();

        var benchmarks = await db.RankedMapPointCurves
            .Where(x => x.PointId == _point)
            .ToDictionaryAsync(x => x.RankedMapId, x => x.BenchmarkAccuracies);
        var total = await db.MemberPointStats
            .SingleAsync(x => x.PlayerId == player && x.PointId == _point && x.CategoryId == null);

        benchmarks[_map].Should().Equal(0.9, 0.9);
        benchmarks[new RankedMapId(2)].Should().Equal(0.9, 0.8);
        total.Points.Should().Be(125 + 0.95f * 120);
    }

    [Test]
    public async Task CurveBatch_ShouldIncludeATiedImprovementToAnExistingPass()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new CurveQueue();

        await SeedIngestionAsync(database, 1, 2, true);

        using var http = IngestionClient(1, 900, 700);
        await using var provider = Services(database, new StatsQueries(), http, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(2), IngestionAccount(2), default);
        await queue.DrainAsync();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), default);
        // Player 2 improves from 70% to 90% before the curve job for player 1 runs.
        await database.AddScoreAsync(3, 900, playerId: 2);
        await queue.DrainAsync();

        var curve = await database.Context.RankedMapPointCurves.SingleAsync(x => x.RankedMapId == _map);

        curve.BenchmarkAccuracies.Should().Equal(0.9, 0.9);
    }

    [Test]
    public async Task CurveBatch_ShouldIncludeATieThatArrivesDuringRescoring()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new CurveQueue();
        var arrival = new AddPlayOnSecondPublication(database);

        await SeedIngestionAsync(database, 1, 3, true);
        await database.AddScoreAsync(3, 800, playerId: 2);

        using var http = IngestionClient(1, 900);
        await using var provider = Services(database, arrival, http, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), default);
        await queue.DrainAsync();

        var curve = await database.Context.RankedMapPointCurves.SingleAsync(x => x.RankedMapId == _map);

        curve.BenchmarkAccuracies.Should().Equal(0.9, 0.9, 0.8);
        var total = await database.Context.MemberPointStats
            .SingleAsync(x => x.PlayerId == new PlayerId(2) && x.PointId == _point && x.CategoryId == null);

        total.Points.Should().Be(115);
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task CurveBatch_ShouldRestoreProgressWhenTheFirstAchievementWriteFailsAfterRanking(int maps)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var queue = new CurveQueue();
        var failure = new FailAchievementWrite();
        var player = new PlayerId(2);

        await SeedIngestionAsync(database, maps, 2, true);

        using var http = IngestionClient(maps, 900);
        await using var provider = Services(database, failure, http, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), default);

        // The curve job discovers stored plays for a second member before their own import ranks them.
        await database.AddScoreAsync(3, 700, playerId: 2);
        if (maps == 2) await AddSecondMapPlayAsync(database);

        failure.Armed = true;
        await queue.DrainAsync();

        failure.Armed.Should().BeFalse();
        (await db.PointGivingRankedScores.CountAsync(x => x.PlayerId == player && x.IsSelected)).Should().Be(maps);
        (await db.ContextMembers.SingleAsync(x => x.PlayerId == player)).Xp.Should().Be(Xp.TryCreate(maps * 10).Value);
        var stats = await db.MemberAchievementStats.Where(x => x.PlayerId == player).ToArrayAsync();
        var curve = await db.RankedMapPointCurves.SingleAsync(x => x.RankedMapId == _map);

        stats.Should().HaveCount(1 + maps / 2).And.OnlyContain(x => x.IsEarned);
        stats.Should().ContainSingle(x => x.PassCount == maps);
        curve.BenchmarkAccuracies.Should().Equal(0.9, 0.7);
    }

    private static async Task AddSecondMapPlayAsync(PointCurveTestDatabase database)
    {
        var second = await database.AddScoreAsync(4, 800, playerId: 2);

        await database.Context.Scores
            .Where(x => x.Id == second.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SongDifficultyId, new SongDifficultyId(2)));
    }

    private sealed class AddPlayOnSecondPublication(PointCurveTestDatabase database) : DbCommandInterceptor
    {
        private int _publications;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            // The second publication already read the 90% and 80% plays. The next scoring pass sees the tie.
            if (command.CommandText.Contains("INSERT INTO \"RankedMapPointCurves\"", StringComparison.Ordinal)
                && ++_publications == 2)
                await database.AddScoreAsync(4, 900, playerId: 3);

            return result;
        }
    }

    private sealed class FailAchievementWrite : DbCommandInterceptor
    {
        public bool Armed { get; set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Armed
                && command.CommandText.Contains("MERGE INTO \"MemberAchievementStats\"", StringComparison.Ordinal))
            {
                Armed = false;
                throw new InvalidOperationException("Simulated failure saving achievement progress.");
            }

            return ValueTask.FromResult(result);
        }
    }
}