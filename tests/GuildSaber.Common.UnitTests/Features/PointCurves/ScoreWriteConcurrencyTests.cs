using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedScores;
using JetBrains.Annotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GuildSaber.Common.UnitTests.Features.PointCurves;

[PublicAPI]
public class ScoreWriteConcurrencyTests
{
    private readonly RankedMapId _map = new(1);
    private readonly Point.PointId _point = new(3);

    private sealed class UnusedQueue : IHeavyBackgroundTaskQueue
    {
        public ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem, CancellationToken token = default)
            => throw new InvalidOperationException("This fixture uses an editable curve with no publication.");

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken token)
            => throw new NotSupportedException();
    }

    private sealed class InlineQueue : IHeavyBackgroundTaskQueue
    {
        public ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem, CancellationToken token = default)
            => workItem(token);

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken token)
            => throw new NotSupportedException();
    }

    private sealed class CandidateReadPause : DbCommandInterceptor
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("FROM \"RankedScores\"", StringComparison.Ordinal)) return result;

            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    private sealed class LockProbe : DbCommandInterceptor
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource? Release { get; init; }
        public int CandidateReads { get; private set; }
        public int RankWrites { get; private set; }
        public bool UsedTransaction { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            UsedTransaction |= eventData.Context?.Database.CurrentTransaction is not null;

            if (command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && Entered.TrySetResult() && Release is { } release)
                await release.Task.WaitAsync(cancellationToken);

            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            UsedTransaction |= eventData.Context?.Database.CurrentTransaction is not null;

            if (command.CommandText.Contains("FROM \"RankedScores\"", StringComparison.Ordinal))
                CandidateReads++;

            return ValueTask.FromResult(result);
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DENSE_RANK()", StringComparison.Ordinal)) RankWrites += result;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class ContextReadPause : DbCommandInterceptor
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"ContextMembers\"", StringComparison.Ordinal)
                && command.CommandText.Contains("\"Points\"", StringComparison.Ordinal)
                && Entered.TrySetResult())
                await Release.Task.WaitAsync(cancellationToken);

            return result;
        }
    }

    private sealed class RankFailure(string sqlState) : DbCommandInterceptor
    {
        public int Attempts { get; private set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("DENSE_RANK()", StringComparison.Ordinal) || ++Attempts != 1)
                return result;

            await using var failure = command.Connection!.CreateCommand();
            failure.Transaction = command.Transaction;
            failure.CommandText =
                $"DO $$ BEGIN RAISE EXCEPTION 'Retry score writes' USING ERRCODE = '{sqlState}'; END $$;";
            await failure.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }

    private sealed class LostRankingCommit : DbTransactionInterceptor
    {
        public bool FailNextRankingCommit { get; set; }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            // Ignore the earlier raw-score commit. PostgreSQL has already persisted the ranked candidate here.
            if (!FailNextRankingCommit || eventData.Context?.ChangeTracker.Entries<RankedScore>().Any() != true)
                return Task.CompletedTask;

            FailNextRankingCommit = false;
            throw new TimeoutException("Lost the response to the ranking commit.");
        }
    }

    private static ServiceProvider Services(
        PointCurveTestDatabase database, IInterceptor? interceptor = null, bool retry = false,
        IHeavyBackgroundTaskQueue? queue = null)
        => new ServiceCollection()
            .AddLogging()
            .AddHybridCache()
            .Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton(queue ?? new UnusedQueue())
            .AddScoped(_ => database.CreateContext(interceptor, retry))
            .AddScoped<PointCurveService>()
            .AddTransient<ScoreAddOrUpdatePipeline>()
            .AddTransient<MapPointCurvePipeline>()
            .AddTransient<MemberRemovalPipeline>()
            .AddTransient<MemberPointStatsPipeline>()
            .AddTransient<MemberStatsPipeline>()
            .AddTransient<MemberAchievementStatsPipeline>()
            .BuildServiceProvider();

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IncomingScore_ShouldDiscardANewPlayWhenThePlatformIdChangesOwnerDuringImport(bool beatLeader)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var score = await database.AddScoreAsync(1, 600, beatLeader: beatLeader);

        await db.Scores.ExecuteDeleteAsync();
        var linked = SteamId.TryCreate(76561198126131670).Value;

        await db.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, linked));
        var stored = await database.AddScoreAsync(2, 500, beatLeader: beatLeader);

        await database.AddPlayerAsync(2);

        await using var provider = Services(database, retry: true);
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        await using var transaction = await db.Database.BeginTransactionAsync(token);

        await db.Players
            .Where(x => x.Id == score.PlayerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, (SteamId?)null), token);
        await db.Players
            .Where(x => x.Id == new PlayerId(2))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, linked), token);

        var import = scores.ImportAsync(score, linked, token);

        await PostgresTestServer.WaitForBlockedCommandAsync(db, import, token);
        import.IsCompleted.Should().BeFalse();
        await transaction.CommitAsync(token);

        (await import).Should().BeNull();
        var remaining = await db.Scores.SingleAsync(token);

        remaining.Id.Should().Be(stored.Id);
        remaining.PlayerId.Should().Be(stored.PlayerId);
        (await db.RankedScores.AnyAsync(token)).Should().BeFalse();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IncomingScore_ShouldAcceptAPlatformIdLinkedThroughTheOtherProvider(bool beatLeader)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var score = await database.AddScoreAsync(1, 600, beatLeader: beatLeader);

        await db.Scores.ExecuteDeleteAsync();
        var linked = SteamId.TryCreate(76561198126131670).Value;

        if (beatLeader)
            await db.Players.ExecuteUpdateAsync(setters =>
                setters.SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)linked));
        else
            await db.Players.ExecuteUpdateAsync(setters =>
                setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId)linked));

        await using var provider = Services(database, retry: true);
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();

        (await scores.ImportAsync(score, linked, CancellationToken.None)).Should().NotBeNull();
        (await db.Scores.SingleAsync()).PlayerId.Should().Be(score.PlayerId);
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task CurveRefresh_ShouldWaitForMemberRemovalBeforeReadingBenchmarks()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(1, 950);
        await database.AddScoreAsync(2, 800, playerId: 2);
        await using var writer = Services(database, queue: new InlineQueue());
        await using var writerScope = writer.CreateAsyncScope();
        var guild = new GuildId(2);
        var curves = writerScope.ServiceProvider.GetRequiredService<PointCurveService>();
        (await curves.UpdateSettingsAsync(guild, _point, new PointCurveRequests.UpdateSettings(
                [new PointCurveRequests.Sample(0, 100), new PointCurveRequests.Sample(32, 100)],
                [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, 1)], 0.25,
                new PointCurveRequests.Policy.ScoreDerivedMapCurve([0.8])), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        (await database.Context.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.95, 0.8);

        var probe = new LockProbe();
        await using var reader = Services(database, probe, retry: true);
        await using var readerScope = reader.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var db = writerScope.ServiceProvider.GetRequiredService<ServerDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(timeout.Token);
        await writerScope.ServiceProvider.GetRequiredService<MemberRemovalPipeline>()
            .RemoveRankingsAsync(guild, new PlayerId(1), timeout.Token);

        var refresh = readerScope.ServiceProvider.GetRequiredService<PointCurveService>()
            .RefreshAsync(_map, _point, timeout.Token);
        await Task.WhenAny(probe.Entered.Task, refresh);
        var readsBeforeCommit = probe.CandidateReads;
        await transaction.CommitAsync(timeout.Token);

        (await refresh).Should().BeTrue();
        readsBeforeCommit.Should().Be(0);
        (await database.Context.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.8);
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task Recalculation_ShouldWaitBeforeReadingCandidatesAndPreserveAConcurrentConfirmation()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.Context.RankedMaps.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.Requirements.NeedConfirmation, true));
        var raw = await database.AddScoreAsync(1, 600);
        await using var initial = Services(database);
        await using var initialScope = initial.CreateAsyncScope();
        await initialScope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .ExecuteAsync(raw, token: CancellationToken.None);

        var pause = new CandidateReadPause();
        var probe = new LockProbe();
        await using var writer = Services(database, pause);
        await using var reader = Services(database, probe);
        await using var writerScope = writer.CreateAsyncScope();
        await using var readerScope = reader.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var writing = writerScope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .RecalculatePlayerScoresForMapAsync(_map, _point, new PlayerId(1), token: timeout.Token);
        Task<bool>? reading = null;
        Task? confirming = null;

        try
        {
            await pause.Entered.Task.WaitAsync(timeout.Token);
            reading = readerScope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
                .RecalculatePlayerScoresForMapAsync(_map, _point, new PlayerId(1), token: timeout.Token);

            await probe.Entered.Task.WaitAsync(timeout.Token);
            probe.CandidateReads.Should().Be(0);
            reading.IsCompleted.Should().BeFalse();

            confirming = database.AddVerdictAsync(raw.Id);
        }
        finally
        {
            pause.Release.TrySetResult();
            await writing;
            if (reading is not null) await reading;
            if (confirming is not null) await confirming;
        }

        await initialScope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .RecalculatePlayerScoresForMapAsync(_map, _point, new PlayerId(1), token: timeout.Token);

        var selected = await database.Context.RankedScores.SingleAsync(x => x.IsSelected, timeout.Token);
        selected.Should().BeOfType<AcceptedRankedScore>().Which.Rank.Should().Be(1);
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task ConcurrentScoreAndMapRefreshes_ShouldKeepOneSelectionAndConsistentRanks()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddPlayerAsync(2);
        var first = await database.AddScoreAsync(1, 600);
        var second = await database.AddScoreAsync(2, 800, playerId: 2);
        await using var provider = Services(database);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        await Task.WhenAll(Enumerable.Range(0, 12).Select(async index =>
        {
            await using var scope = provider.CreateAsyncScope();
            var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
            var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();

            switch (index % 3)
            {
                case 0:
                    await scores.ExecuteAsync(index % 2 == 0 ? first : second, token: timeout.Token);
                    break;
                case 1:
                    await scores.RecalculatePlayerScoresForMapAsync(
                        _map, _point, new PlayerId(index % 2 + 1), token: timeout.Token);
                    break;
                case 2:
                    await RankedScoreUpdateRankPipeline.UpdateRanksForRankedMapsAsync([_map], db, token: timeout.Token);
                    break;
            }
        }));

        var selected = await database.Context.PointGivingRankedScores
            .Where(x => x.IsSelected)
            .OrderBy(x => x.Rank)
            .ToArrayAsync(timeout.Token);

        selected.Should().HaveCount(2);
        selected.Select(x => x.PlayerId.Value).Should().Equal(2, 1);
        selected.Select(x => x.Rank).Should().Equal(1, 2);
        (await database.Context.RankedScores.CountAsync(timeout.Token)).Should().Be(2);
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task RankRefresh_ShouldSkipUnchangedRowsAndLeaveOtherMapsAvailable()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var raw = await database.AddScoreAsync(1, 600);
        var probe = new LockProbe();
        await using var provider = Services(database, probe);
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .ExecuteAsync(raw, token: CancellationToken.None);
        var previousWrites = probe.RankWrites;
        var db = scope.ServiceProvider.GetRequiredService<ServerDbContext>();

        await RankedScoreUpdateRankPipeline.UpdateRanksForRankedMapsAsync([_map], db);
        probe.RankWrites.Should().Be(previousWrites);

        await using var blocker = database.CreateContext();
        await using var transaction = await blocker.Database.BeginTransactionAsync();
        await RankedScoreUpdateRankPipeline.LockMapsAsync([_map], blocker, CancellationToken.None);

        await RankedScoreUpdateRankPipeline.UpdateRanksForRankedMapsAsync([new RankedMapId(2)], db)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task UnrankedScore_ShouldAvoidTransactionsAndRankedScoreQueries()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var raw = await database.AddScoreAsync(1, 600);
        await database.Context.RankedMaps.Where(x => x.Id == _map).ExecuteDeleteAsync();
        var probe = new LockProbe();
        await using var provider = Services(database, probe);
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .ExecuteAsync(raw, token: CancellationToken.None);

        probe.UsedTransaction.Should().BeFalse();
        probe.CandidateReads.Should().Be(0);
        probe.Entered.Task.IsCompleted.Should().BeFalse();
    }

    [Test]
    [Arguments(PostgresErrorCodes.SerializationFailure)]
    [Arguments(PostgresErrorCodes.DeadlockDetected)]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task RankingFailure_ShouldRollbackCandidateWritesAndRetryWithoutDuplicates(string sqlState)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var raw = await database.AddScoreAsync(1, 600);
        var failure = new RankFailure(sqlState);
        await using var provider = Services(database, failure, retry: true);
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .ExecuteAsync(raw, token: CancellationToken.None);

        failure.Attempts.Should().Be(2);
        var selected = await database.Context.PointGivingRankedScores.SingleAsync();
        selected.RankedMapId.Should().Be(_map);
        selected.IsSelected.Should().BeTrue();
        selected.Rank.Should().Be(1);
        (await database.Context.Scores.CountAsync()).Should().Be(1);
        scope.ServiceProvider.GetRequiredService<ServerDbContext>().ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task LostRankingCommitResponse_ShouldStillRefreshAnExistingCurveForTheNewLeader()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var fault = new LostRankingCommit();
        await using var provider = Services(database, fault, retry: true, queue: new InlineQueue());
        await using var scope = provider.CreateAsyncScope();
        var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var linked = SteamId.TryCreate(76561198126131670).Value;

        await database.AddScoreAsync(1, 800);
        await database.AddPlayerAsync(2);
        (await curves.UpdateSettingsAsync(new GuildId(2), _point, new PointCurveRequests.UpdateSettings(
                [new PointCurveRequests.Sample(0, 100), new PointCurveRequests.Sample(32, 100)],
                [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, 1)], 0.25,
                new PointCurveRequests.Policy.ScoreDerivedMapCurve([0.8])), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        (await db.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.8);

        var leader = await database.AddScoreAsync(2, 900, playerId: 2);

        await db.Scores.Where(x => x.Id == leader.Id).ExecuteDeleteAsync();
        await db.Players.Where(x => x.Id == leader.PlayerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, linked));
        fault.FailNextRankingCommit = true;
        await scores.ImportLiveAsync(leader, linked, CancellationToken.None);

        fault.FailNextRankingCommit.Should().BeFalse();
        (await db.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.9, 0.8);
        var ranked = await db.PointGivingRankedScores.OrderBy(x => x.Rank).ToArrayAsync();

        ranked.Select(x => x.ScoreId).Should().Equal(leader.Id, new ScoreId(1));
        ranked.Select(x => (float)x.RawPoints).Should().Equal(125f, 120f);
        (await db.MemberPointStats.SingleAsync(x => x.PlayerId == new PlayerId(1))).Points.Should().Be(120);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task LiveScore_ShouldKeepRawPlayOnFailureAndRetryWithoutDuplicateRanks(bool retry)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var raw = await database.AddScoreAsync(1, 600);
        var linked = SteamId.TryCreate(76561198126131670).Value;

        await db.Scores.ExecuteDeleteAsync();
        await db.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, linked));
        raw.Id = default;

        var failure =
            new RankFailure(retry ? PostgresErrorCodes.SerializationFailure : PostgresErrorCodes.RaiseException);
        await using var provider = Services(database, failure, retry);
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        Func<Task> import = () => scores.ImportLiveAsync(raw, linked, CancellationToken.None);

        if (!retry)
        {
            await import.Should().ThrowAsync<PostgresException>();
            (await db.Scores.CountAsync()).Should().Be(1);
            (await db.RankedScores.AnyAsync()).Should().BeFalse();
            (await db.MemberPointStats.AnyAsync()).Should().BeFalse();
        }

        await import();

        failure.Attempts.Should().Be(2);
        (await db.Scores.CountAsync()).Should().Be(1);
        (await db.PointGivingRankedScores.SingleAsync()).Rank.Should().Be(1);
        (await db.MemberPointStats.SingleAsync()).PassCount.Should().Be(1);
    }

    [Test]
    public async Task LiveScore_ShouldIgnoreUnownedPlaysAndSkipProgressForUnrankedMaps()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var raw = await database.AddScoreAsync(1, 600);
        var linked = SteamId.TryCreate(76561198126131670).Value;

        await db.Scores.ExecuteDeleteAsync();
        await using var provider = Services(database);
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();

        await scores.ImportLiveAsync(raw, linked, CancellationToken.None);
        (await db.Scores.AnyAsync()).Should().BeFalse();

        await db.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.SteamId, linked));
        await db.MapVersions.ExecuteDeleteAsync();
        await scores.ImportLiveAsync(raw, linked, CancellationToken.None);

        (await db.Scores.CountAsync()).Should().Be(1);
        (await db.RankedScores.AnyAsync()).Should().BeFalse();
        (await db.MemberPointStats.AnyAsync()).Should().BeFalse();
    }

    [Test]
    [Arguments(PointCurvePolicy.Shared)]
    [Arguments(PointCurvePolicy.EditableMapCurve)]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task WaitingScore_ShouldPreserveACompletedSettingsRecalculation(PointCurvePolicy policy)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var raw = await database.AddScoreAsync(1, 600);
        var probe = new LockProbe
        {
            Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        await using var provider = Services(database, probe, queue: new InlineQueue());
        await using var scope = provider.CreateAsyncScope();
        await using var settingsScope = provider.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var waiting = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .ExecuteAsync(raw, token: timeout.Token);

        try
        {
            await probe.Entered.Task.WaitAsync(timeout.Token);

            (await settingsScope.ServiceProvider.GetRequiredService<PointCurveService>()
                    .UpdateSettingsAsync(new GuildId(2), _point,
                        new PointCurveRequests.UpdateSettings(
                            [new PointCurveRequests.Sample(0, 200), new PointCurveRequests.Sample(32, 200)],
                            [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, 1)], 0.5,
                            policy == PointCurvePolicy.Shared
                                ? new PointCurveRequests.Policy.Shared()
                                : new PointCurveRequests.Policy.EditableMapCurve()), timeout.Token))
                .IsSuccess.Should().BeTrue();

            ((float)(await database.Context.PointGivingRankedScores.SingleAsync(timeout.Token)).RawPoints)
                .Should().Be(260);
        }
        finally
        {
            probe.Release.TrySetResult();
            await waiting;
        }

        ((float)(await database.Context.PointGivingRankedScores.SingleAsync(timeout.Token)).RawPoints)
            .Should().Be(260);
        (await waiting).ImpactedContextsWithPoints.Single().Points.Single().CurveSettings.AccuracyBonusRatio
            .Should().Be(0.5);
    }

    [Test]
    [Arguments(PointCurvePolicy.Shared)]
    [Arguments(PointCurvePolicy.EditableMapCurve)]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task LateCacheFill_ShouldPreserveACompletedSettingsRecalculation(PointCurvePolicy policy)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var raw = await database.AddScoreAsync(1, 600);
        var pause = new ContextReadPause();
        await using var provider = Services(database, pause, queue: new InlineQueue());
        await using var scope = provider.CreateAsyncScope();
        await using var settingsScope = provider.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var waiting = scores.ExecuteAsync(raw, token: timeout.Token);

        try
        {
            await pause.Entered.Task.WaitAsync(timeout.Token);

            (await settingsScope.ServiceProvider.GetRequiredService<PointCurveService>()
                    .UpdateSettingsAsync(new GuildId(2), _point,
                        new PointCurveRequests.UpdateSettings(
                            [new PointCurveRequests.Sample(0, 200), new PointCurveRequests.Sample(32, 200)],
                            [new PointCurveRequests.Sample(0, 0), new PointCurveRequests.Sample(1, 1)], 0.5,
                            policy == PointCurvePolicy.Shared
                                ? new PointCurveRequests.Policy.Shared()
                                : new PointCurveRequests.Policy.EditableMapCurve()), timeout.Token))
                .IsSuccess.Should().BeTrue();

            ((float)(await database.Context.PointGivingRankedScores.SingleAsync(timeout.Token)).RawPoints)
                .Should().Be(260);
        }
        finally
        {
            pause.Release.TrySetResult();
            await waiting;
        }

        ((float)(await database.Context.PointGivingRankedScores.SingleAsync(timeout.Token)).RawPoints)
            .Should().Be(260);
        await scores.ExecuteAsync(raw, token: timeout.Token);
        ((float)(await database.Context.PointGivingRankedScores.SingleAsync(timeout.Token)).RawPoints)
            .Should().Be(260);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task WaitingScore_ShouldUseVersionsAndRequirementsCommittedByARevision(bool removeVersion)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var raw = await database.AddScoreAsync(1, 600);
        var probe = new LockProbe();
        await using var provider = Services(database, probe);
        await using var scope = provider.CreateAsyncScope();
        await using var blocker = database.CreateContext();
        await using var transaction = await blocker.Database.BeginTransactionAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await RankedScoreUpdateRankPipeline.LockMapsAsync([_map], blocker, timeout.Token);
        var waiting = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .ExecuteAsync(raw, token: timeout.Token);

        try
        {
            await probe.Entered.Task.WaitAsync(timeout.Token);

            if (removeVersion)
                await blocker.MapVersions.Where(x => x.RankedMapId == _map).ExecuteDeleteAsync(timeout.Token);
            else
                await blocker.RankedMaps.Where(x => x.Id == _map).ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Requirements.NeedConfirmation, true), timeout.Token);

            await transaction.CommitAsync(timeout.Token);
        }
        finally
        {
            await transaction.DisposeAsync();
            await waiting;
        }

        if (removeVersion)
            (await database.Context.RankedScores.CountAsync(timeout.Token)).Should().Be(0);
        else
            (await database.Context.RankedScores.SingleAsync(timeout.Token)).Should().BeOfType<PendingRankedScore>();
    }
}
