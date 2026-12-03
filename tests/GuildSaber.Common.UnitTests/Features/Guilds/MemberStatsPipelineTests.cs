using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Color = System.Drawing.Color;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public class MemberStatsPipelineTests
{
    private static readonly RankedMapId _map = new(1);
    private static readonly Point.PointId _point = new(3);

    private sealed class UnusedQueue : IHeavyBackgroundTaskQueue
    {
        public ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem, CancellationToken token = default)
            => throw new InvalidOperationException("These fixtures do not publish native curves.");

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken token)
            => throw new NotSupportedException();
    }

    private sealed class StatsQueries : DbCommandInterceptor
    {
        public int CategoryReads { get; private set; }
        public int AchievementReads { get; private set; }

        public void Reset() => (CategoryReads, AchievementReads) = (0, 0);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"Categories\"", StringComparison.Ordinal))
                CategoryReads++;

            if (command.CommandText.Contains("FROM \"Achievements\"", StringComparison.Ordinal))
                AchievementReads++;

            return ValueTask.FromResult(result);
        }
    }

    private sealed class MemberLockProbe(Task? pauseAfterLock = null) : DbCommandInterceptor
    {
        public TaskCompletionSource<int> Backend { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LockAcquired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal)
                && command.Connection is NpgsqlConnection connection)
                Backend.TrySetResult(connection.ProcessID);

            return ValueTask.FromResult(result);
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (pauseAfterLock is not null && command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                LockAcquired.TrySetResult();
                await pauseAfterLock.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    private static ServiceProvider Services(PointCurveTestDatabase database, StatsQueries queries)
        => new ServiceCollection()
            .AddLogging()
            .AddHybridCache()
            .Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IBackgroundTaskQueue>(new BackgroundTaskQueue(16))
            .AddScoped<ScoreVerdictService>()
            .AddSingleton<IHeavyBackgroundTaskQueue>(new UnusedQueue())
            .AddSingleton(_ => new HttpClient())
            .AddTransient<BeatLeaderApi>()
            .AddTransient<ScoreSaberApi>()
            .AddScoped(_ => database.CreateContext(queries))
            .AddScoped<HmdResolverService>()
            .AddScoped<ControllerResolverService>()
            .AddScoped<PointCurveService>()
            .AddTransient<ScoreAddOrUpdatePipeline>()
            .AddTransient<PlayerScoresPipeline>()
            .AddTransient<MapPointCurvePipeline>()
            .AddTransient<MemberStatsPipeline>()
            .AddTransient<MemberPointStatsPipeline>()
            .AddTransient<MemberAchievementStatsPipeline>()
            .AddTransient<AddRankedMapPipeline>()
            .AddTransient<EditRankedMapPipeline>()
            .AddTransient<CopyContextRankingsPipeline>()
            .AddTransient<ApplyMapProposalPipeline>()
            .BuildServiceProvider();

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ContextRankingCopy_ShouldRemapCategoriesAndEvaluateStoredScoresInTarget(bool needsApproval)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var play = await database.AddScoreAsync(1, 800);
        if (needsApproval) await database.AddScoreAsync(2, 650);
        var db = database.Context;
        var guildId = new GuildId(2);
        var sourceId = new ContextId(2);
        var targetId = new ContextId(3);
        var playerId = new PlayerId(1);
        var point = await db.Points.AsTracking().SingleAsync();
        point.WeightingSettings = WeightingSettings.Default;
        var source = await db.RankedMaps.AsTracking().Include(x => x.Categories).SingleAsync();
        var category = new Category
        {
            GuildId = guildId, ContextId = sourceId, Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };
        source.Categories.Add(category);
        source.Requirements = source.Requirements with { NeedConfirmation = needsApproval };
        db.AddRange(
            new Context
            {
                Id = targetId, GuildId = guildId, Type = Context.EContextType.Temporary,
                Info = new ContextInfo("XP Progression", ""), Points = [point]
            },
            new ContextMember { GuildId = guildId, ContextId = targetId, PlayerId = playerId },
            new DiffStarAchievement(default, targetId,
                new AchievementInfo("Pass XP", Color.White), default, default,
                DifficultyStar.CreateUnsafe(0), 1) { PerPassXp = Xp.TryCreate(10).Value });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await ResetSeededRankingSequencesAsync(db);

        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (needsApproval)
        {
            await services.GetRequiredService<ScoreAddOrUpdatePipeline>()
                .RecalculatePlayerScoresForMapAsync(source.Id, point.Id, playerId);
            await database.AddVerdictAsync(play.Id);
        }

        var pipeline = services.GetRequiredService<CopyContextRankingsPipeline>();
        (await pipeline.ExecuteAsync(sourceId, sourceId, playerId, CancellationToken.None)).Error.Should()
            .BeOfType<CopyContextRankingsPipeline.CopyError.InvalidTarget>();
        var rankings = (await pipeline.ExecuteAsync(sourceId, targetId, playerId, CancellationToken.None)).Value;
        rankings.Should().Be(new CopyContextRankingsPipeline.CopySummary(1, 1));

        var copy = await db.RankedMaps
            .Where(x => x.ContextId == targetId)
            .Include(x => x.Categories)
            .Include(x => x.MapVersions)
            .Include(x => x.Thread)
            .AsSplitQuery()
            .SingleAsync();
        copy.Requirements.Should().Be(source.Requirements);
        copy.Rating.Should().Be(source.Rating);
        copy.Thread.IsLegacyImport.Should().BeFalse();
        copy.MapVersions.Should().ContainSingle().Which.SongDifficultyId.Should().Be(new SongDifficultyId(1));
        var copiedCategory = copy.Categories.Should().ContainSingle().Which;
        copiedCategory.Id.Should().NotBe(category.Id);
        copiedCategory.ContextId.Should().Be(targetId);
        copiedCategory.Info.Should().Be(category.Info);

        var initialRank = (await db.MapProposals.OfType<AcceptedProposal>().Where(x => x.ThreadId == copy.ThreadId)
                .Include(x => ((MapProposalChange.Rank)x.Change).Categories)
                .Include(x => ((MapProposalChange.Rank)x.Change).MapVersions).AsSplitQuery().SingleAsync()).Change
            .Should().BeOfType<MapProposalChange.Rank>().Which;
        initialRank.Categories.Should().ContainSingle().Which.CategoryId.Should().Be(copiedCategory.Id);
        initialRank.MapVersions.Should().ContainSingle().Which.PlayModeName.Should().Be("Standard");

        (await pipeline.ExecuteAsync(sourceId, targetId, playerId, CancellationToken.None)).Error.Should()
            .BeOfType<CopyContextRankingsPipeline.CopyError.TargetNotEmpty>();
        if (needsApproval)
            (await db.GuildScoreVerdicts.SingleAsync()).ScoreId.Should().Be(play.Id);

        await pipeline.RefreshScoresAsync(targetId, CancellationToken.None);
        var score = await db.RankedScores.OfType<PointGivingRankedScore>().SingleAsync(x => x.ContextId == targetId);
        if (needsApproval)
        {
            score.Should().BeOfType<AcceptedRankedScore>();
            score.ScoreId.Should().Be(play.Id);
            var pending = await db.PendingRankedScores
                .Where(x => x.ContextId == targetId)
                .Select(x => x.ScoreId)
                .ToArrayAsync();
            pending.Should().Equal(new ScoreId(2));
        }

        score.RankedMapId.Should().Be(copy.Id);
        var categoryStats = await db.MemberPointStats.SingleAsync(x => x.ContextId == targetId
                                                                       && x.PlayerId == playerId
                                                                       && x.CategoryId == copiedCategory.Id);
        categoryStats.PassCount.Should().Be(1);
        categoryStats.Points.Should().Be(score.RawPoints);
        (await db.ContextMembers.SingleAsync(x => x.ContextId == targetId)).Xp.Should().Be(Xp.TryCreate(10).Value);
        (await db.ContextMembers.SingleAsync(x => x.ContextId == sourceId)).Xp.Should().BeNull();
        (await db.RankedMaps.CountAsync()).Should().Be(2);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuildVerdict_ShouldApplyToPointsAndMembersAddedAfterTheCopy(bool playerJoinsLater)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var copy = scope.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>();
        var db = database.Context;
        var sourceId = new ContextId(2);
        var targetId = new ContextId(3);
        var guildId = new GuildId(2);
        var playerId = new PlayerId(1);
        var play = await database.AddScoreAsync(1, 800);

        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.NeedConfirmation, true));
        await scores.RecalculatePlayerScoresForMapAsync(_map, _point, playerId);
        await database.AddVerdictAsync(play.Id);

        // A second point can be enabled after moderation of the first one.
        var source = await db.Contexts
            .AsTracking()
            .Include(x => x.Points)
            .SingleAsync();
        var point = source.Points.Single();
        var otherPoint = new Point
        {
            Id = new Point.PointId(4),
            GuildId = guildId,
            Info = PointInfo.TryCreate("CPP", "Independent confirmation").Value,
            CurveSettings = point.CurveSettings
        };
        source.Points.Add(otherPoint);
        var target = new Context
        {
            Id = targetId,
            GuildId = guildId,
            Info = new ContextInfo("Target", ""),
            Points = [otherPoint]
        };
        var member = new ContextMember { ContextId = targetId, GuildId = guildId, PlayerId = playerId };
        if (playerJoinsLater)
            target.Points.Add(point);
        else
            db.Add(member);

        db.Add(target);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await scores.RecalculatePlayerScoresForMapAsync(_map, otherPoint.Id, playerId);
        (await db.AcceptedRankedScores.AnyAsync(x => x.PointId == otherPoint.Id && x.ScoreId == play.Id))
            .Should().BeTrue();

        await ResetSeededRankingSequencesAsync(db);
        (await copy.ExecuteAsync(sourceId, targetId, playerId, CancellationToken.None)).IsSuccess.Should().BeTrue();
        var targetMap = await db.RankedMaps
            .Where(x => x.ContextId == targetId)
            .Select(x => x.Id)
            .SingleAsync();
        await scores.RecalculatePlayerScoresForMapAsync(targetMap, _point, playerId);
        var verdicts = scope.ServiceProvider.GetRequiredService<ScoreVerdictService>();
        (await verdicts.SetAsync(guildId, play.Id, ScoreVerdictDecision.Refused, false, CancellationToken.None))
            .Value.Should().Be(ScoreVerdictService.WriteOutcome.Updated);
        if (playerJoinsLater)
        {
            db.Add(member);
        }
        else
        {
            target = await db.Contexts
                .AsTracking()
                .Include(x => x.Points)
                .SingleAsync(x => x.Id == targetId);
            target.Points.Add(await db.Points.AsTracking().SingleAsync(x => x.Id == _point));
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        if (playerJoinsLater)
            await scores.ExecuteAsync(play);
        else
            await copy.RefreshScoresAsync(targetId, CancellationToken.None);

        var refused = await db.RefusedRankedScores
            .Where(x => x.ContextId == targetId)
            .Select(x => x.PointId)
            .ToArrayAsync();
        refused.Should().BeEquivalentTo([_point, otherPoint.Id]);
        (await db.GuildScoreVerdicts.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task GuildVerdict_ShouldSurviveMapRequirementChangesAndReopenAcrossContexts()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var copy = scope.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>();
        var db = database.Context;
        var sourceId = new ContextId(2);
        var intermediateId = new ContextId(3);
        var targetId = new ContextId(4);
        var playerId = new PlayerId(1);
        var guildId = new GuildId(2);
        var play = await database.AddScoreAsync(1, 800);
        var invalidPlay = await database.AddScoreAsync(2, 650);

        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.NeedConfirmation, true));
        await scores.RecalculatePlayerScoresForMapAsync(_map, _point, playerId);
        foreach (var approved in new[] { play, invalidPlay })
            await database.AddVerdictAsync(approved.Id);
        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.NeedConfirmation, false));
        await scores.RecalculatePlayerScoresForMapAsync(_map, _point, playerId);

        db.AddRange(
            new Context { Id = intermediateId, GuildId = guildId, Info = new ContextInfo("Intermediate", "") },
            new Context
            {
                Id = targetId, GuildId = guildId, Info = new ContextInfo("Target", ""),
                Points = [await db.Points.AsTracking().SingleAsync()]
            },
            new ContextMember { ContextId = targetId, GuildId = guildId, PlayerId = playerId });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await ResetSeededRankingSequencesAsync(db);
        (await copy.ExecuteAsync(sourceId, intermediateId, playerId, CancellationToken.None)).IsSuccess.Should()
            .BeTrue();
        (await copy.ExecuteAsync(intermediateId, targetId, playerId, CancellationToken.None)).IsSuccess.Should()
            .BeTrue();

        var maps = db.RankedMaps.Where(x => x.ContextId == targetId);
        var targetMap = await maps.Select(x => x.Id).SingleAsync();
        await maps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.MinAccuracy, Accuracy.TryCreate(75).Value));
        await scores.RecalculatePlayerScoresForMapAsync(targetMap, _point, playerId);
        (await db.AcceptedRankedScores.SingleAsync(x => x.ContextId == targetId)).ScoreId.Should().Be(play.Id);
        (await db.InvalidRankedScores.SingleAsync(x => x.ContextId == targetId)).ScoreId.Should().Be(invalidPlay.Id);

        await maps.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.Requirements.MinAccuracy, (Accuracy?)null)
            .SetProperty(x => x.Requirements.NeedConfirmation, true));
        await scores.RecalculatePlayerScoresForMapAsync(targetMap, _point, playerId);
        (await db.AcceptedRankedScores.CountAsync(x => x.ContextId == targetId)).Should().Be(2);

        var verdicts = scope.ServiceProvider.GetRequiredService<ScoreVerdictService>();
        var queue = scope.ServiceProvider.GetRequiredService<IBackgroundTaskQueue>();
        (await verdicts.SetAsync(guildId, play.Id, ScoreVerdictDecision.Refused, false, CancellationToken.None))
            .Value.Should().Be(ScoreVerdictService.WriteOutcome.Updated);
        await (await queue.DequeueAsync(CancellationToken.None))(CancellationToken.None);
        (await db.RefusedRankedScores.CountAsync(x => x.ScoreId == play.Id)).Should().Be(2);
        (await verdicts.RemoveAsync(guildId, play.Id, CancellationToken.None)).Should().BeTrue();
        await (await queue.DequeueAsync(CancellationToken.None))(CancellationToken.None);
        (await db.PendingRankedScores.SingleAsync(x => x.ScoreId == play.Id)).ContextId.Should().Be(targetId);
        (await db.ValidRankedScores.SingleAsync(x => x.ScoreId == play.Id)).ContextId.Should().Be(sourceId);
    }

    private static Task<int> ResetSeededRankingSequencesAsync(ServerDbContext db)
        => db.Database.ExecuteSqlRawAsync("""
                                          SELECT setval(pg_get_serial_sequence('"RankedMaps"', 'Id'), (SELECT MAX("Id") FROM "RankedMaps"));
                                          SELECT setval(pg_get_serial_sequence('"MapRequestThreads"', 'Id'), (SELECT MAX("Id") FROM "MapRequestThreads"));
                                          """);

    [Test]
    [Arguments(false, true)]
    [Arguments(true, true)]
    [Arguments(true, false)]
    public async Task ProposalApplication_ShouldRefreshEachMemberOnceAfterScoring(
        bool addedVersion, bool fetchLeaderboardScores)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(1, 600);
        await database.AddScoreAsync(2, 800, playerId: 2);

        if (!fetchLeaderboardScores)
            await database.Context.SongDifficulties.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.BLLeaderboardId, BLLeaderboardId.CreateUnsafe("1"))
                .SetProperty(x => x.SSLeaderboardId, SSLeaderboardId.CreateUnsafe(1)));

        var queries = new StatsQueries();
        await using var provider = Services(database, queries);
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>()
            .ExecuteAsync(_map, addedVersion ? [new SongDifficultyId(1)] : [], CancellationToken.None,
                fetchLeaderboardScores: fetchLeaderboardScores);

        // Each member refresh reads categories once and achievements once for this point.
        queries.CategoryReads.Should().Be(2);
        queries.AchievementReads.Should().Be(2);

        var stats = await database.Context.MemberPointStats
            .OrderBy(x => x.PlayerId)
            .ToArrayAsync();

        stats.Should().HaveCount(2);
        stats[0].Points.Should().Be(115);
        stats[1].Points.Should().Be(120);
        stats.Should().OnlyContain(x => x.PassCount == 1);
    }

    [Test]
    public async Task PointRefresh_ShouldClearFormerPassesWithoutRefreshingUnrelatedMembers()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(1, 600);

        database.Context.Achievements.Add(new DiffStarAchievement(
            new AchievementId(1), new ContextId(2),
            new AchievementInfo("One pass", Color.White), default, default,
            DifficultyStar.CreateUnsafe(0), 1));

        await database.Context.SaveChangesAsync();
        database.Context.ChangeTracker.Clear();

        var queries = new StatsQueries();
        await using var provider = Services(database, queries);
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>()
            .ExecuteAsync(_map, _point, regenerate: false, token: CancellationToken.None);

        (await database.Context.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();

        await database.Context.Scores.ExecuteDeleteAsync();
        queries.Reset();

        await scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>()
            .RecalculateForPointAsync(_point, CancellationToken.None);

        queries.CategoryReads.Should().Be(1);
        queries.AchievementReads.Should().Be(1);

        var stats = await database.Context.MemberPointStats.SingleAsync();

        stats.PlayerId.Should().Be(new PlayerId(1));
        stats.Points.Should().Be(0);
        stats.PassCount.Should().Be(0);

        (await database.Context.MemberAchievementStats.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task AchievementRefresh_ShouldRetryConcurrentInsertWhenXpIsUnchanged()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var playerId = new PlayerId(1);
        var guildId = new GuildId(2);
        var contextId = new ContextId(2);
        database.Context.Achievements.Add(new XpThresholdAchievement(default, contextId,
            new AchievementInfo("First XP level", Color.White), default, default, default));
        await database.Context.SaveChangesAsync();
        await database.Context.ContextMembers.ExecuteUpdateAsync(update => update.SetProperty(x => x.Xp, default(Xp)));

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstProbe = new MemberLockProbe(release.Task);
        var secondProbe = new MemberLockProbe();
        await using var firstDb = database.CreateContext(firstProbe, retry: true);
        await using var secondDb = database.CreateContext(secondProbe, retry: true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        var first = new MemberAchievementStatsPipeline(firstDb, NullLogger<MemberAchievementStatsPipeline>.Instance)
            .ExecuteAsync(playerId, guildId, contextId, token);
        var second = Task.CompletedTask;
        try
        {
            await firstProbe.LockAcquired.Task.WaitAsync(token);
            second = new MemberAchievementStatsPipeline(secondDb, NullLogger<MemberAchievementStatsPipeline>.Instance)
                .ExecuteAsync(playerId, guildId, contextId, token);
            var backend = await secondProbe.Backend.Task.WaitAsync(token);
            while (!await database.Context.Database.SqlQuery<bool>($"""
                                                                    SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid = {backend} AND wait_event_type = 'Lock') AS "Value"
                                                                    """).SingleAsync(token))
                await Task.Delay(25, token);
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(first, second);
        }

        (await database.Context.MemberAchievementStats.SingleAsync(token)).IsEarned.Should().BeTrue();
    }

    [Test]
    public async Task PlayerRecalculation_ShouldInitializeAchievementsWithoutScoresOrPoints()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var context = await database.Context.Contexts.AsTracking().Include(x => x.Points).SingleAsync();
        context.Points.Clear();
        database.Context.Achievements.Add(new XpThresholdAchievement(default, context.Id,
            new AchievementInfo("First XP level", Color.White), default, default, default));
        await database.Context.SaveChangesAsync();

        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
            .RecalculatePlayerScoresAsync(new PlayerId(1), CancellationToken.None);

        (await database.Context.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
    }
}