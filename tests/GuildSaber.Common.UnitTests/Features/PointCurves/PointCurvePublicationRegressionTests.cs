using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using JetBrains.Annotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.PointCurves;

[PublicAPI]
public class PointCurvePublicationRegressionTests
{
    private static readonly ContextId _contextId = new(2);
    private static readonly RankedMapId _mapId = new(1);
    private static readonly PointId _pointId = new(3);

    private sealed class RecordingQueue : IHeavyBackgroundTaskQueue
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem, CancellationToken token = default)
        {
            Interlocked.Increment(ref _count);

            return ValueTask.CompletedTask;
        }

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class LostCurveCommit(Func<CancellationToken, Task>? beforeRetry = null) : DbTransactionInterceptor
    {
        private bool _failed;

        public override async Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (_failed) return;

            _failed = true;

            if (beforeRetry is not null) await beforeRetry(cancellationToken);

            throw new TimeoutException("Lost the curve commit response.");
        }
    }

    private sealed class OverrideReadGate(int expectedReaders) : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _continue =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource _readsCompleted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _readers;

        public Task WaitForReadersAsync() => _readsCompleted.Task.WaitAsync(TimeSpan.FromSeconds(15));

        public void Release() => _continue.TrySetResult();

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("FROM \"RankedMapPointCurves\"", StringComparison.Ordinal)
                || Interlocked.Increment(ref _readers) > expectedReaders)
                return result;

            if (Volatile.Read(ref _readers) == expectedReaders)
                _readsCompleted.TrySetResult();

            await _continue.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);

            return result;
        }
    }

    private static ServiceProvider Services(PointCurveTestDatabase database, RecordingQueue queue)
        => new ServiceCollection()
            .AddLogging()
            .AddHybridCache()
            .Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHeavyBackgroundTaskQueue>(queue)
            .AddScoped(_ => database.CreateContext())
            .AddScoped<PointCurveService>()
            .AddTransient<ScoreAddOrUpdatePipeline>()
            .AddTransient<MapPointCurvePipeline>()
            .AddTransient<MemberPointStatsPipeline>()
            .AddTransient<MemberStatsPipeline>()
            .AddTransient<MemberAchievementStatsPipeline>()
            .BuildServiceProvider();

    private static ServerDbContext ContextWithGate(PointCurveTestDatabase database, OverrideReadGate gate)
        => database.CreateContext(gate);

    private static PointCurveRequests.PutCurve Curve(double maximum)
        => new(
            [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, maximum)]);

    [Test]
    public async Task LostSettingsCommit_ShouldPreserveAnEditMadeBeforeRetry()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);
        var failure = new LostCurveCommit(token => database.Context.Points.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.CurveSettings.MapCurvePolicy, PointCurvePolicy.EditableMapCurve), token));
        await using var db = database.CreateContext(failure, retry: true);
        var curves = new PointCurveService(db, TimeProvider.System, queue,
            provider.GetRequiredService<IServiceScopeFactory>(), provider.GetRequiredService<HybridCache>());

        var result = await curves.UpdateSettingsAsync(new GuildId(2), _pointId,
            new PointCurveRequests.UpdateSettings(
                [new PointCurveRequests.Sample(32, 100), new PointCurveRequests.Sample(0, 100)], [], 0,
                new PointCurveRequests.Policy.Shared()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        (await database.Context.Points.Select(x => x.CurveSettings.MapCurvePolicy).SingleAsync())
            .Should().Be(PointCurvePolicy.EditableMapCurve);
        queue.Count.Should().Be(1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LostManualCommit_ShouldQueueEachChangeOnce(bool remove)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);

        if (remove)
        {
            await using var scope = provider.CreateAsyncScope();
            var seed = scope.ServiceProvider.GetRequiredService<PointCurveService>();

            (await seed.PutAsync(_contextId, _mapId, _pointId, Curve(0.4), CancellationToken.None))
                .IsSuccess.Should().BeTrue();
        }

        var queued = queue.Count;
        await using var db = database.CreateContext(new LostCurveCommit(), retry: true);
        var curves = new PointCurveService(db, TimeProvider.System, queue,
            provider.GetRequiredService<IServiceScopeFactory>(), provider.GetRequiredService<HybridCache>());
        var result = remove
            ? await curves.DeleteAsync(_contextId, _mapId, _pointId, CancellationToken.None)
            : await curves.PutAsync(_contextId, _mapId, _pointId, Curve(0.4), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        (await database.Context.RankedMapPointCurves.AnyAsync()).Should().Be(!remove);
        queue.Count.Should().Be(queued + 1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ManualEdit_ShouldRespectAPolicyChangeInProgress(bool remove)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);
        await using var scope = provider.CreateAsyncScope();
        var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
        var db = database.Context;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await db.Points.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.CurveSettings.MapCurvePolicy, PointCurvePolicy.Shared), token);

        var edit = remove
            ? curves.DeleteAsync(_contextId, _mapId, _pointId, token)
            : curves.PutAsync(_contextId, _mapId, _pointId, Curve(0.4), token);

        await PostgresTestServer.WaitForBlockedCommandAsync(db, edit, token);

        // A synchronized removal must still be able to lock its second map while the policy edit waits
        // for its first map's overrides. Holding a map row while waiting on the point would deadlock all three.
        await db.Database.ExecuteSqlRawAsync("""SELECT 1 FROM "RankedMaps" FOR UPDATE NOWAIT""", token);
        await transaction.CommitAsync(token);

        var result = await edit;

        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeOfType<PointCurveError.ReadOnly>();
        (await db.RankedMapPointCurves.AnyAsync(token)).Should().BeFalse();
        queue.Count.Should().Be(0);
    }

    [Test]
    public async Task GeneratedCurve_ShouldNotOverwriteANewEditablePolicy()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);
        await using var scope = provider.CreateAsyncScope();
        var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var db = database.Context;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;

        await db.Points.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.CurveSettings.MapCurvePolicy, PointCurvePolicy.ScoreDerivedMapCurve), token);
        await database.AddScoreAsync(1, 900);
        await scores.RecalculatePlayerScoresForMapAsync(_mapId, _pointId, new PlayerId(1), token: token);

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await db.Points.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.CurveSettings.MapCurvePolicy, PointCurvePolicy.EditableMapCurve), token);

        var refresh = curves.RefreshAsync(_mapId, _pointId, token);

        await PostgresTestServer.WaitForBlockedCommandAsync(db, refresh, token);
        await transaction.CommitAsync(token);

        (await refresh).Should().BeFalse();
        (await db.RankedMapPointCurves.AnyAsync(token)).Should().BeFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConcurrentFirstPuts_ShouldUpsertOneRowAndQueueOnlyChangedSamples(bool identical)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);
        var gate = new OverrideReadGate(2);
        await using var firstContext = ContextWithGate(database, gate);
        await using var secondContext = ContextWithGate(database, gate);
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var first = new PointCurveService(firstContext, TimeProvider.System, queue, scopes,
            provider.GetRequiredService<HybridCache>());
        var second = new PointCurveService(secondContext, TimeProvider.System, queue, scopes,
            provider.GetRequiredService<HybridCache>());

        var firstPut = first.PutAsync(_contextId, _mapId, _pointId, Curve(0.4), CancellationToken.None);
        var secondPut = second.PutAsync(
            _contextId, _mapId, _pointId, Curve(identical ? 0.4 : 0.8), CancellationToken.None);

        try
        {
            await gate.WaitForReadersAsync();
            gate.Release();

            var results = await Task.WhenAll(firstPut, secondPut);

            results.Should().OnlyContain(result => result.IsSuccess);
            queue.Count.Should().Be(identical ? 1 : 2);

            var stored = await database.Context.RankedMapPointCurves
                .SingleAsync();

            stored.Curve.Points[0].Y.Should().BeOneOf(0.4, identical ? 0.4 : 0.8);
            stored.Curve.Points[1].Should().Be(new CurvePoint(0, 0));

            (await first.PutAsync(_contextId, _mapId, _pointId, Curve(0.6), CancellationToken.None))
                .IsSuccess.Should().BeTrue();

            (await database.Context.RankedMapPointCurves
                .SingleAsync()).Curve.Points[0].Y.Should().Be(0.6);
            queue.Count.Should().Be(identical ? 2 : 3);
        }
        finally
        {
            gate.Release();
        }
    }

    [Test]
    public async Task PutAfterAnOverlappingEdit_ShouldQueueReweightEvenWhenItsInitialReadMatched()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);
        await using var scope = provider.CreateAsyncScope();
        var current = scope.ServiceProvider.GetRequiredService<PointCurveService>();

        await current.PutAsync(_contextId, _mapId, _pointId, Curve(0.4), CancellationToken.None);

        var gate = new OverrideReadGate(1);
        await using var delayedContext = ContextWithGate(database, gate);
        var delayed = new PointCurveService(
            delayedContext, TimeProvider.System, queue, provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<HybridCache>());
        var delayedPut = delayed.PutAsync(_contextId, _mapId, _pointId, Curve(0.4), CancellationToken.None);

        try
        {
            await gate.WaitForReadersAsync();

            (await current.PutAsync(_contextId, _mapId, _pointId, Curve(0.8), CancellationToken.None))
                .IsSuccess.Should().BeTrue();

            gate.Release();

            (await delayedPut).IsSuccess.Should().BeTrue();
            (await database.Context.RankedMapPointCurves
                .SingleAsync()).Curve.Points[0].Y.Should().Be(0.4);
            queue.Count.Should().Be(3);
        }
        finally
        {
            gate.Release();
        }
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task UnchangedGeneratedSamples_ShouldStillPublishNewBenchmarkMetadata()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var point = await database.Context.Points
            .AsTracking()
            .SingleAsync();

        point.CurveSettings = point.CurveSettings with
        {
            MapCurvePolicy = PointCurvePolicy.ScoreDerivedMapCurve,
            RunnerUpRewardFractions = [0.8, 0.6, 0.4]
        };

        await database.Context.SaveChangesAsync();
        database.Context.ChangeTracker.Clear();

        var queue = new RecordingQueue();
        await using var provider = Services(database, queue);
        await using var scope = provider.CreateAsyncScope();
        var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();

        await database.AddScoreAsync(1, 1000);
        await scores.RecalculatePlayerScoresForMapAsync(
            _mapId, _pointId, new PlayerId(1), token: CancellationToken.None);

        (await curves.RefreshAsync(_mapId, _pointId, CancellationToken.None)).Should().BeTrue();

        var original = await database.Context.RankedMapPointCurves
            .SingleAsync();

        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(2, 1000, playerId: 2);
        await scores.RecalculatePlayerScoresForMapAsync(
            _mapId, _pointId, new PlayerId(2), token: CancellationToken.None);

        (await curves.RefreshAsync(_mapId, _pointId, CancellationToken.None)).Should().BeFalse();

        var updated = await database.Context.RankedMapPointCurves
            .SingleAsync();

        updated.Curve.Points.Should().Equal(original.Curve.Points);
        updated.BenchmarkAccuracies.Should().Equal(1, 1);
        queue.Count.Should().Be(0);
    }
}