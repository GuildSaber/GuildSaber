using System.Data.Common;
using System.Net;
using System.Security.Claims;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts;
using GuildSaber.Api.Features.MapRequests.Services;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Features.Scores;
using GuildSaber.Api.Features.Scores.Jobs;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Result;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models.Responses;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Color = System.Drawing.Color;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;
using ScoreSaberResponses = GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;
using StatisticsRetry = GuildSaber.Database.Models.Server.Scores.BeatLeaderScore.EStatisticsRetry;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static readonly RankedMapId _map = new(1);
    private static readonly PointId _point = new(3);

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
        public string? PointSettingsRead { get; private set; }
        public int PointStatUpdates { get; private set; }
        public int AchievementDefinitionReads { get; private set; }

        public void Reset() => (PointStatUpdates, AchievementDefinitionReads) = (0, 0);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("MERGE INTO \"MemberPointStats\"", StringComparison.Ordinal))
                PointStatUpdates++;

            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("WeightingSettings_Multiplier", StringComparison.Ordinal))
                PointSettingsRead = command.CommandText;

            // The grouped pass counts also use the achievement table. Only definitions load prerequisite groups.
            if (command.CommandText.Contains("FROM \"Achievements\"", StringComparison.Ordinal)
                && command.CommandText.Contains("\"AchievementPrerequisiteGroups\"", StringComparison.Ordinal))
                AchievementDefinitionReads++;

            return ValueTask.FromResult(result);
        }
    }

    private sealed class MemberLockProbe(Task? pauseAfterLock = null) : DbCommandInterceptor
    {
        public TaskCompletionSource<int> Backend { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LockAcquired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal)
                && command.Connection is NpgsqlConnection connection)
                Backend.TrySetResult(connection.ProcessID);

            return ValueTask.FromResult(result);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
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

    private sealed class PauseBeforeAdvisoryLock(
        TaskCompletionSource reached,
        Task resume,
        string function = "pg_advisory_xact_lock") : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(function, StringComparison.Ordinal))
            {
                reached.TrySetResult();
                await resume.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    private sealed class ScoreHandler(Func<Uri, CancellationToken, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => respond(request.RequestUri!, token);
    }

    private static HttpResponseMessage ScoreStatisticsResponse() => new(HttpStatusCode.OK)
    {
        Content = new StringContent("""
                                    {
                                      "winTracker": {
                                        "won": true, "endTime": 1, "nbOfPause": 0, "totalPauseDuration": 0,
                                        "jumpDistance": 1, "averageHeight": 1, "averageHeadPosition": null,
                                        "totalScore": 800, "maxScore": 1000
                                      },
                                      "hitTracker": {
                                        "maxStreak": null, "leftTiming": 0, "rightTiming": 0, "leftMiss": 0,
                                        "rightMiss": 0, "leftBadCuts": 0, "rightBadCuts": 0, "leftBombs": 0,
                                        "rightBombs": 0
                                      },
                                      "accuracyTracker": {
                                        "accRight": 0, "accLeft": 0, "leftPreswing": 0, "rightPreswing": 0,
                                        "leftPostSwing": 0, "rightPostSwing": 0, "leftTimeDependence": 0,
                                        "rightTimeDependence": 0, "leftAverageCut": [], "rightAverageCut": [],
                                        "gridAcc": [], "fcAcc": 0
                                      },
                                      "scoreGraphTracker": {"graph":[]}
                                    }
                                    """)
    };

    private static ServiceProvider Services(
        PointCurveTestDatabase database, DbCommandInterceptor queries,
        HttpClient? client = null, IHeavyBackgroundTaskQueue? heavyQueue = null,
        IBackgroundTaskQueue? queue = null, bool deferHistoryRanks = false)
        => new ServiceCollection()
            .Configure<ScoreImportSettings>(x => x.DeferHistoryRanks = deferHistoryRanks)
            .AddLogging()
            .AddHybridCache()
            .Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton(queue ?? new BackgroundTaskQueue(16))
            .AddScoped<ScoreVerdictService>()
            .AddSingleton(heavyQueue ?? new UnusedQueue())
            .AddSingleton(_ => client ?? new HttpClient())
            .AddTransient<BeatLeaderApi>()
            .AddTransient<ScoreSaberApi>()
            .AddScoped(_ => database.CreateContext(queries))
            .AddScoped<HmdResolverService>()
            .AddScoped<ControllerResolverService>()
            .AddScoped<PointCurveService>()
            .AddTransient<ScoreAddOrUpdatePipeline>()
            .AddTransient<RetryBeatLeaderScoreStatisticsJob>()
            .AddSingleton<PlatformPlayerLookup>()
            .AddTransient<PlayerScoresPipeline>()
            .AddTransient<MapPointCurvePipeline>()
            .AddTransient<MemberStatsPipeline>()
            .AddTransient<MemberPointStatsPipeline>()
            .AddTransient<MemberAchievementStatsPipeline>()
            .AddTransient<AddRankedMapPipeline>()
            .AddTransient<EditRankedMapPipeline>()
            .AddTransient<CopyContextRankingsPipeline>()
            .AddTransient<ApplyMapProposalPipeline>()
            .AddTransient<MapProposalService>()
            .AddTransient<RankedMapLimitService>()
            .AddTransient<MapProposalReviewService>()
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
            Id = new PointId(4),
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
            .ExecuteAsync(_map, addedVersion ? [new SongDifficultyId(1)] : [],
                fetchLeaderboardScores: fetchLeaderboardScores);

        // Both members share one point update and one read of the achievement definitions.
        queries.PointStatUpdates.Should().Be(1);
        queries.AchievementDefinitionReads.Should().Be(1);

        var stats = await database.Context.MemberPointStats
            .OrderBy(x => x.PlayerId)
            .ToArrayAsync();

        stats.Should().HaveCount(2);
        stats[0].Points.Should().Be(115);
        stats[1].Points.Should().Be(120);
        stats.Should().OnlyContain(x => x.PassCount == 1);
    }

    [Test]
    public async Task SyncedRevision_ShouldRemovePassesCommittedWhileWaitingForTheMapLock()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var play = await database.AddScoreAsync(1, 800);
        var map = await db.RankedMaps.SingleAsync();
        var version = await db.MapVersions.SingleAsync();
        var original = await db.SongDifficulties.SingleAsync();
        var replacement = new SongDifficulty
        {
            Id = new SongDifficultyId(2), SongId = original.SongId, GameModeId = original.GameModeId,
            Difficulty = EDifficulty.Expert, Stats = original.Stats
        };
        var target = new ContextId(3);
        db.AddRange(replacement,
            new Context
            {
                Id = target, GuildId = map.GuildId, Info = new ContextInfo("Target", ""),
                Points = [await db.Points.AsTracking().SingleAsync()]
            },
            new ContextMember { ContextId = target, GuildId = map.GuildId, PlayerId = play.PlayerId },
            new DiffStarAchievement(default, target, new AchievementInfo("One pass", Color.White),
                default, Xp.TryCreate(10).Value, default, 1));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await ResetSeededRankingSequencesAsync(db);

        await using var scoring = Services(database, new StatsQueries());
        await using var scorer = scoring.CreateAsyncScope();
        var copy = scorer.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>();
        (await copy.ExecuteAsync(map.ContextId, target, play.PlayerId, default)).IsSuccess.Should().BeTrue();
        var revision = new SubmittedProposal
        {
            ThreadId = map.ThreadId, AuthorId = play.PlayerId, CreatedAt = play.SetAt, SubmittedAt = play.SetAt,
            Change = new MapProposalChange.Rank
            {
                Requirements = map.Requirements,
                Rating = new MapProposalRating { AccStar = map.Rating.AccStar, DiffStar = map.Rating.DiffStar },
                MapVersions =
                [
                    new MapProposalVersion
                    {
                        SongDifficultyId = replacement.Id, PlayModeId = version.PlayModeId, PlayModeName = "Standard"
                    }
                ]
            }
        };
        db.AddRange(revision, new ContextSync
        {
            GuildId = map.GuildId, SourceContextId = map.ContextId, TargetContextId = target
        });
        await db.SaveChangesAsync();

        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var reviewing = Services(database, new PauseBeforeAdvisoryLock(reached, resume.Task));
        await using var reviewer = reviewing.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        var review = reviewer.ServiceProvider.GetRequiredService<MapProposalReviewService>()
            .AcceptAsync(map.ContextId, revision.Id, play.PlayerId, bypassVoteRequirements: true, token);
        try
        {
            await reached.Task.WaitAsync(token);
            await scorer.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
                .RecalculatePlayerScoresAsync(play.PlayerId, token);
            (await db.RankedScores.CountAsync(x => x.IsSelected, token)).Should().Be(2);
            (await db.MemberAchievementStats.SingleAsync(token)).IsEarned.Should().BeTrue();
        }
        finally
        {
            resume.TrySetResult();
        }

        (await review).Should().BeOfType<MapProposalReviewService.ReviewResponse.Accepted>();
        var queue = reviewer.ServiceProvider.GetRequiredService<IBackgroundTaskQueue>();
        await (await queue.DequeueAsync(token))(token);

        (await db.RankedScores.AnyAsync(token)).Should().BeFalse();
        (await db.Scores.SingleAsync(token)).Id.Should().Be(play.Id);
        (await db.MemberPointStats.ToArrayAsync(token)).Should().HaveCount(2)
            .And.OnlyContain(x => x.PassCount == 0 && x.Points == 0);
        (await db.MemberAchievementStats.AnyAsync(token)).Should().BeFalse();
        (await db.ContextMembers.SingleAsync(x => x.ContextId == target, token)).Xp.Should().Be(default(Xp));
    }

    [Test]
    public async Task PointRefresh_ShouldKeepSinglePrecisionForUnweightedTotals()
    {
        const int maps = 6;
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;

        await SeedIngestionAsync(database, maps, 1);
        var point = await db.Points.AsTracking().SingleAsync(x => x.Id == _point);

        point.WeightingSettings = default;
        await db.SaveChangesAsync();

        using var http = IngestionClient(maps, 812);
        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await history.ImportBeatLeaderScoresAsync(new PlayerId(1), IngestionAccount(1), default);

        // The unweighted SQL sum accumulates six 120.3f values in the column's original precision.
        var total = await db.MemberPointStats.SingleAsync(x => x.PointId == _point);

        total.Points.Should().Be(721.8f);
        await VerifyUnweightedTotalsAsync(db, maps);
    }

    [Test]
    public async Task PointRefresh_ShouldBatchWeightedAndUnweightedPointsForMembersWithAndWithoutPasses()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;

        await PointCurveTestDatabase.AddMapsAsync(db, 2);
        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(1, 800);
        var second = await database.AddScoreAsync(2, 600);

        await db.Scores
            .Where(x => x.Id == second.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SongDifficultyId, new SongDifficultyId(2)));

        var context = await db.Contexts
            .AsTracking()
            .Include(x => x.Points)
            .SingleAsync();
        var cap = context.Points.Single();
        var fixedPoint = new Point
        {
            GuildId = context.GuildId, Info = PointInfo.TryCreate("CPP", "Pass points").Value,
            CurveSettings = cap.CurveSettings with { AccuracyBonusRatio = 0 }
        };

        cap.WeightingSettings = WeightingSettings.Default;
        context.Points.Add(fixedPoint);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var queries = new StatsQueries();
        await using var provider = Services(database, queries);
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var members = scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>();
        var candidates = db.ContextMembers.Select(x => x.PlayerId);

        foreach (var play in await db.Scores.ToArrayAsync())
            await scores.ExecuteAsync(play);

        await members.ExecuteAsync(context, candidates, refreshAchievements: false);

        queries.PointStatUpdates.Should().Be(1);
        queries.AchievementDefinitionReads.Should().Be(0);
        var stats = await db.MemberPointStats.ToArrayAsync();

        stats.Should().HaveCount(4);
        stats.Where(x => x.PlayerId == new PlayerId(2)).Should().HaveCount(2)
            .And.OnlyContain(x => x.PassCount == 0 && x.Points == 0);
        stats.Should().ContainSingle(x => x.PointId == cap.Id && x.PassCount == 2 && x.Points == 229.25f);
        stats.Should().ContainSingle(x => x.PointId == fixedPoint.Id && x.PassCount == 2 && x.Points == 200);
    }

    [Test]
    public async Task PointRefresh_ShouldCountASharedPassOnceOverallAndOnceInEachMatchingCategory()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddScoreAsync(1, 800);
        var db = database.Context;
        var context = await db.Contexts.Include(x => x.Points).SingleAsync();
        var map = await db.RankedMaps.AsTracking().Include(x => x.Categories).SingleAsync();
        var categories = new[] { "Jumps", "Tech", "Streams" }.Select(name => new Category
        {
            GuildId = context.GuildId, ContextId = context.Id, Info = CategoryInfo.TryCreate(name, name).Value
        }).ToArray();
        db.Categories.AddRange(categories);
        map.Categories.Add(categories[0]);
        map.Categories.Add(categories[1]);
        await db.SaveChangesAsync();

        await using var provider = Services(database, new StatsQueries());
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        var playerId = new PlayerId(1);
        await first.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .RecalculatePlayerScoresForMapAsync(map.Id, _point, playerId);
        await Task.WhenAll(
            first.ServiceProvider.GetRequiredService<MemberPointStatsPipeline>().ExecuteAsync(playerId, context),
            second.ServiceProvider.GetRequiredService<MemberPointStatsPipeline>().ExecuteAsync(playerId, context));

        var stats = await db.MemberPointStats.ToArrayAsync();
        stats.Should().HaveCount(4);
        stats.Where(x => x.CategoryId != categories[2].Id)
            .Select(x => (x.PassCount, x.Points))
            .Should().HaveCount(3).And.AllBeEquivalentTo((1, 120f));
        stats.Should().ContainSingle(x => x.CategoryId == categories[2].Id && x.PassCount == 0 && x.Points == 0);
    }

    [Test]
    public async Task RankedMapExclusion_ShouldKeepPassProgressAndRewardsWhenTheScoreIsRanked()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddScoreAsync(1, 600);
        var db = database.Context;
        var context = new ContextId(2);
        var achievement = new DiffStarAchievement(default, context, new AchievementInfo("One pass", Color.White),
            default, Xp.TryCreate(10).Value, default, 1)
        {
            ExcludeFromRankedMaps = true, PerPassXp = Xp.TryCreate(2.5f).Value
        };
        db.Achievements.Add(achievement);
        await db.SaveChangesAsync();

        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>()
            .ExecuteAsync(_map, _point, regenerate: false, token: CancellationToken.None);

        var stat = await db.MemberAchievementStats.SingleAsync();
        stat.AchievementId.Should().Be(achievement.Id);
        stat.PassCount.Should().Be(1);
        stat.IsEarned.Should().BeTrue();
        (await db.ContextMembers.SingleAsync()).Xp.Should().Be(Xp.TryCreate(12.5f).Value);
        var scores = await RankedScoreEndpoints.GetRankedScoresAsync(context, db, new ClaimsPrincipal(), default);
        scores.Value.Data.Single().RankedMap.Achievements.Should().BeEmpty();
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
            .RecalculateForPointAsync(_point, null, CancellationToken.None);

        queries.PointStatUpdates.Should().Be(1);
        queries.AchievementDefinitionReads.Should().Be(1);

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
    public async Task ScoreSaberPlayerScores_ShouldPropagateCallerCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        using var http = new HttpClient(new ScoreHandler((_, token) =>
        {
            cancellation.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(token);
        })) { BaseAddress = new Uri("https://scoresaber.test/") };

        var linked = ScoreSaberId.TryParse("76561198126131670").Value;
        var request = new ScoreSaberApi.PaginatedRequestOptions<PlayerScoresSortBy>(Page: 1);
        var scores = new ScoreSaberApi(http).GetPlayerScores(linked, request, cancellation.Token);
        await using var pages = scores.GetAsyncEnumerator();

        await pages.Invoking(x => x.MoveNextAsync().AsTask()).Should().ThrowAsync<OperationCanceledException>();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ScoreSaberImport_ShouldRefreshAPointBackfilledBetweenBatches(bool separateWorker)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var (leaderboard, first, _) = LiveScore(111, native, ScoreSaberResponses.PlayOutcome.Clear);
        var second = LiveScore(112, native, ScoreSaberResponses.PlayOutcome.Clear).Score with
        {
            Accuracy = 0.9, ModifiedScore = 900, UnmodifiedScore = 900
        };
        // A repeated play flushes the first batch before the next page starts downloading.
        var play = new ScoreSaberResponses.PlayerScore(first, leaderboard);
        var firstPage = new ScoreSaberResponses.ScoreCollection<ScoreSaberResponses.PlayerScore>(
            [play, play], new ScoreSaberResponses.PaginationMetadata(1, 2, 3, 2));
        var secondPage = new ScoreSaberResponses.ScoreCollection<ScoreSaberResponses.PlayerScore>(
            [new ScoreSaberResponses.PlayerScore(second, leaderboard)],
            new ScoreSaberResponses.PaginationMetadata(2, 2, 3, 2));
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        using var http = new HttpClient(new ScoreHandler(async (uri, token) =>
        {
            if (uri.AbsolutePath != $"/api/v2/players/{native}/scores")
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            if (uri.Query.Contains("page=1"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(firstPage) };

            reached.TrySetResult();
            await resume.Task.WaitAsync(token);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(secondPage) };
        })) { BaseAddress = new Uri("https://scoresaber.test/") };
        var queue = new HeavyBackgroundTaskQueue(1);
        await using var provider = Services(database, new StatsQueries(), http, queue);
        await using var worker = separateWorker ? Services(database, new StatsQueries(), heavyQueue: queue) : null;
        await using var scope = provider.CreateAsyncScope();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        var import = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
            .ImportScoreSaberScoresAsync(new PlayerId(1), native, token);

        try
        {
            await reached.Task.WaitAsync(token);
            var context = await db.Contexts.AsTracking().Include(x => x.Points).SingleAsync(token);
            var point = new Point
            {
                GuildId = context.GuildId,
                Info = PointInfo.TryCreate("AP", "Accuracy points").Value,
                CurveSettings = context.Points.Single().CurveSettings with { MapCurvePolicy = PointCurvePolicy.Shared },
                WeightingSettings = WeightingSettings.Default
            };

            context.Points.Add(point);
            await db.SaveChangesAsync(token);
            await using var writer = (worker ?? provider).CreateAsyncScope();
            await writer.ServiceProvider.GetRequiredService<PointCurveService>()
                .QueuePointRecalculationAsync(point.Id);
            await (await queue.DequeueAsync(token))(token);

            (await db.MemberPointStats.SingleAsync(token)).Points.Should().Be(120);
        }
        finally
        {
            resume.TrySetResult();
            await import;
        }

        (await db.MemberPointStats.ToArrayAsync(token)).Should().HaveCount(2)
            .And.OnlyContain(x => x.PassCount == 1 && x.Points == 122.5f);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ScoreSaberImport_ShouldRefreshCommittedPassesBeforeReportingAFailedPage(bool transportFailure)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var linked = ScoreSaberId.TryParse("76561198126131670").Value;
        var native = ScoreSaberNativeId.TryParse("9151344419390780414").Value;
        var leaderboardId = SSLeaderboardId.TryCreate(123).Value;

        await db.Players.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.LinkedAccounts.ScoreSaberId, linked)
            .SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));
        await db.SongDifficulties.ExecuteUpdateAsync(setters =>
            setters.SetProperty(x => x.SSLeaderboardId, leaderboardId));
        db.Achievements.Add(new DiffStarAchievement(default, new ContextId(2),
            new AchievementInfo("One pass", Color.White), default, default, DifficultyStar.CreateUnsafe(0), 1));
        await db.SaveChangesAsync();

        var now = DateTimeOffset.UtcNow;
        var player = new ScoreSaberResponses.Player(linked, "Player", "Player", "FR", null, "", 0, 0);
        var score = new ScoreSaberResponses.Score(0.8, 0, now, null, true, false,
            ScoreSaberScoreId.TryCreate(101).Value, null, 10, 0, 800, [], true, player,
            ScoreSaberResponses.PlayOutcome.Clear, null, 0, 1, 800, null, 0);
        var nativeScore = score with
        {
            Id = ScoreSaberScoreId.TryCreate(102).Value,
            CreatedAt = now.AddMinutes(-1),
            Player = player with { Id = native }
        };
        var leaderboard = new ScoreSaberResponses.Leaderboard(now, 1,
            new ScoreSaberResponses.Difficulty(leaderboardId, EDifficulty.ExpertPlus,
                SSGameMode.TryCreate("SoloStandard").Value, "_ExpertPlus_SoloStandard"),
            leaderboardId,
            new ScoreSaberResponses.Map(1, new string('a', 40), null, "Test", "", "Artist", "Mapper", 120, "", false),
            1000,
            new ScoreSaberResponses.Realm(0, "Default", ScoreSaberResponses.LeaderboardStatus.Unranked, false, 0, null,
                null, null), 1);
        var firstPage = new ScoreSaberResponses.ScoreCollection<ScoreSaberResponses.PlayerScore>(
            [
                new ScoreSaberResponses.PlayerScore(score, leaderboard),
                new ScoreSaberResponses.PlayerScore(nativeScore, leaderboard)
            ],
            new ScoreSaberResponses.PaginationMetadata(1, 2, 3, 2));
        var pages = 0;
        using var http = new HttpClient(new ScoreHandler((uri, _) =>
        {
            if (uri.AbsolutePath.EndsWith("/stats", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            if (++pages == 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(firstPage)
                });

            if (transportFailure) throw new HttpRequestException("Disconnected");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        })) { BaseAddress = new Uri("https://scoresaber.test/") };

        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await pipeline.Invoking(x => x.ImportScoreSaberScoresAsync(new PlayerId(1), linked, default))
            .Should().ThrowAsync<RustExtensions.ErrorException>().WithMessage("*page 2*");

        pages.Should().Be(2);
        var imported = await db.ScoreSaberScores
            .OrderBy(x => x.ScoreSaberScoreId)
            .Select(x => x.ScoreSaberScoreId)
            .ToArrayAsync();

        imported.Should().Equal(score.Id, nativeScore.Id);
        (await db.MemberPointStats.SingleAsync()).PassCount.Should().Be(1);
        (await db.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BeatLeaderImport_ShouldRecheckTheReturnedSteamIdAfterDownloadingStatistics(bool unlinkSteam)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var linked = BeatLeaderId.TryParse("711").Value;
        var steam = SteamId.TryCreate(76561198126131670).Value;
        var leaderboard = BLLeaderboardId.TryCreate("test").Value;

        await db.Players.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked)
            .SetProperty(x => x.LinkedAccounts.SteamId, steam));
        await db.SongDifficulties.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.BLLeaderboardId, leaderboard));

        var page = 0;
        using var http = new HttpClient(new ScoreHandler(async (uri, token) =>
        {
            if (uri.Host == "cdn.scorestats.beatleader.com")
            {
                if (unlinkSteam && uri.AbsolutePath == "/101.json")
                    await db.Players.ExecuteUpdateAsync(setters =>
                        setters.SetProperty(x => x.LinkedAccounts.SteamId, (SteamId?)null), token);
                return ScoreStatisticsResponse();
            }

            uri.AbsolutePath.Should().Be($"/player/{linked}/scores");
            if (++page > 1) return new HttpResponseMessage(HttpStatusCode.NotFound);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    metadata = new { itemsPerPage = 100, page, total = 2 },
                    data = new[]
                    {
                        PlayerScore(steam, leaderboard, DateTimeOffset.UtcNow, 101, 800, 1),
                        PlayerScore(linked, leaderboard, DateTimeOffset.UtcNow, 102, 900, 2)
                    }
                })
            };
        })) { BaseAddress = new Uri("https://beatleader.test/") };

        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
            .ImportBeatLeaderScoresAsync(new PlayerId(1), linked, default);

        (await db.Players.SingleAsync()).LinkedAccounts.SteamId.HasValue.Should().Be(!unlinkSteam);
        var imported = await db.BeatLeaderScores
            .OrderBy(x => x.BeatLeaderScoreId)
            .Select(x => x.BeatLeaderScoreId)
            .ToArrayAsync();
        var steamScore = BeatLeaderScoreId.TryCreate(101).Value;
        var questScore = BeatLeaderScoreId.TryCreate(102).Value;

        imported.Should().Equal(unlinkSteam ? [questScore] : [steamScore, questScore]);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PlayerImport_ShouldKeepOrderedScoresAndTotalsWhenALaterPageFails(bool failNextPage)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var stored = await database.AddScoreAsync(101, 600, isWin: true);
        await database.Context.BeatLeaderScores.Where(x => x.Id == stored.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.StatisticsRetry,
                failNextPage ? StatisticsRetry.RebuildMapRankings : StatisticsRetry.Download));
        var leaderboardId = BLLeaderboardId.TryCreate("test").Value;
        await database.Context.SongDifficulties.ExecuteUpdateAsync(setters =>
            setters.SetProperty(x => x.BLLeaderboardId, leaderboardId));

        var player = BeatLeaderId.TryParse("76561198126131670").Value;

        await database.Context.Players
            .Where(x => x.Id == stored.PlayerId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, player));
        var otherPlayerScore = Score(103, 800, 4) with { PlayerId = BeatLeaderId.TryParse("76561198126131671").Value };
        var requestedOtherPlayerStatistics = false;
        var lastDownloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lastPageStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var overlappedPages = false;
        var repeatedRequests = 0;
        var pages = 0;
        using var http = new HttpClient(new ScoreHandler(async (uri, token) =>
        {
            if (uri.Host == "cdn.scorestats.beatleader.com")
            {
                if (uri.AbsolutePath == "/103.json")
                {
                    requestedOtherPlayerStatistics = true;
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                }

                if (uri.AbsolutePath == "/102.json")
                {
                    lastDownloadStarted.TrySetResult();
                    await lastPageStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }

                if (++repeatedRequests == 1)
                {
                    await lastDownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
                    overlappedPages = true;
                }
                else if (repeatedRequests == 2)
                {
                    throw new HttpRequestException("CDN disconnected");
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (++pages == 3)
            {
                lastPageStarted.TrySetResult();
                if (failNextPage) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    metadata = new { itemsPerPage = 100, page = pages, total = 4 },
                    data = pages switch
                    {
                        1 => new[] { otherPlayerScore, Score(101, 600, 1) },
                        2 => [Score(101, 600, 2), Score(102, 700, 3)],
                        _ => []
                    }
                })
            };
        }));

        http.BaseAddress = new Uri("https://beatleader.test/");

        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var token = CancellationToken.None;
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
        if (failNextPage)
            await pipeline.Invoking(x => x.ImportBeatLeaderScoresAsync(stored.PlayerId, player, token))
                .Should().ThrowAsync<RustExtensions.ErrorException>()
                .WithMessage("*page 3*");
        else
            await pipeline.ImportBeatLeaderScoresAsync(stored.PlayerId, player, token);

        pages.Should().Be(3);
        requestedOtherPlayerStatistics.Should().BeFalse();
        overlappedPages.Should().BeTrue();
        repeatedRequests.Should().Be(3);
        (await database.Context.BeatLeaderScores.CountAsync(token)).Should().Be(2);
        var updated = await database.Context.BeatLeaderScores.SingleAsync(x => x.Id == stored.Id, token);
        updated.MaxCombo.Should().Be(2);
        updated.Statistics.Should().BeEquivalentTo(stored.Statistics);
        updated.StatisticsRetry.Should().Be(failNextPage ? StatisticsRetry.RebuildMapRankings : null);
        (await database.Context.BeatLeaderScores.SingleAsync(x => x.StatisticsRetry == StatisticsRetry.Download, token))
            .BeatLeaderScoreId.Should().Be(BeatLeaderScoreId.TryCreate(102).Value);
        (await database.Context.MemberPointStats.SingleAsync(token)).PassCount.Should().Be(1);

        ScoreResponse Score(int id, int baseScore, int maxCombo)
            => PlayerScore(player, leaderboardId, stored.SetAt, id, baseScore, maxCombo);
    }

    private static ScoreResponse PlayerScore(
        BeatLeaderId player, BLLeaderboardId leaderboardId, DateTimeOffset setAt, int id, int baseScore, int maxCombo)
        => new()
        {
            Id = BeatLeaderScoreId.TryCreate(id).Value, PlayerId = player, LeaderboardId = leaderboardId,
            BaseScore = baseScore, ModifiedScore = baseScore, MaxCombo = maxCombo,
            TimeSet = setAt.ToUnixTimeSeconds().ToString(), TimePost = 0,
            Accuracy = 0.6f, MaxStreak = null, Rank = 1, Country = "", Replay = "", Modifiers = "",
            BadCuts = 0, MissedNotes = 0, BombCuts = 0, WallsHit = 0, Pauses = 0, FullCombo = false,
            Platform = "", Hmd = default, Controller = default, FcAccuracy = 0, Player = null, Pp = 0,
            BonusPp = 0, PassPP = 0, AccPP = 0, TechPP = 0, FcPp = 0, Weight = 0, ReplaysWatched = 0,
            PlayCount = 1, LastTryTime = 0, ScoreImprovement = null, Offsets = new ReplayOffsets
            {
                Id = 0, Frames = 0, Notes = 0, Walls = 0, Heights = 0, Pauses = 0, SaberOffsets = 0, CustomData = 0
            }
        };

    [Test]
    public async Task StatisticsRetry_ShouldRestoreAPauseLimitedPassAndLeaveOnlyFailedDownloadsPending()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddScoreAsync(101, 600);
        await database.AddScoreAsync(102, 700);
        await database.AddScoreAsync(103, 800);
        await database.AddScoreAsync(104, 900);
        await database.AddScoreAsync(105, 750);
        var db = database.Context;
        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.MaxPauseDurationSec, 1f));
        await db.BeatLeaderScores.Where(x => x.Id != new ScoreId(104))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.StatisticsRetry, StatisticsRetry.Download));

        var requests = new List<string>();
        using var http = new HttpClient(new ScoreHandler((uri, _) =>
        {
            requests.Add(uri.AbsolutePath);
            return Task.FromResult(uri.AbsolutePath switch
            {
                "/101.json" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                "/102.json" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "/103.json" or "/105.json" => ScoreStatisticsResponse(),
                _ => throw new InvalidOperationException(uri.AbsolutePath)
            });
        }));

        var queries = new StatsQueries();
        await using var provider = Services(database, queries, http);
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RetryBeatLeaderScoreStatisticsJob>()
            .DoWorkAsync(CancellationToken.None);

        requests.Should().Equal("/101.json", "/102.json", "/103.json", "/105.json");
        queries.PointStatUpdates.Should().Be(1);
        queries.AchievementDefinitionReads.Should().Be(1);
        (await db.BeatLeaderScores.Where(x => x.StatisticsRetry.HasValue).Select(x => x.Id).ToArrayAsync())
            .Should().Equal(new ScoreId(101));
        (await db.BeatLeaderScores.SingleAsync(x => x.Id == new ScoreId(103))).Statistics!
            .WinTracker.PauseStatistics!.TotalPauseDuration.Should().Be(0);
        (await db.PointGivingRankedScores.SingleAsync(x => x.IsSelected)).ScoreId.Should().Be(new ScoreId(103));
        (await db.MemberPointStats.SingleAsync()).PassCount.Should().Be(1);
    }

    [Test]
    public async Task StatisticsRetry_ShouldFinishRerankingOtherPlayersAfterTheBenchmarkWasSaved()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await database.AddPlayerAsync(2);
        var db = database.Context;
        await db.Database.ExecuteSqlRawAsync("""
                                             UPDATE "Points"
                                             SET "CurveSettings_MapCurvePolicy" = 2,
                                                 "CurveSettings_RunnerUpRewardFractions" = ARRAY[0.8]::double precision[]
                                             """);
        var runnerUp = await database.AddScoreAsync(102, 600, playerId: 2, isWin: true);
        using var http = new HttpClient(new ScoreHandler((_, _) => Task.FromResult(ScoreStatisticsResponse())));
        var queries = new StatsQueries();
        await using var provider = Services(database, queries, http);
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>()
            .ExecuteAsync(_map, _point, regenerate: true);

        var leader = await database.AddScoreAsync(103, 900);
        var leaderScore = db.BeatLeaderScores.Where(x => x.Id == leader.Id);
        await leaderScore.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.StatisticsRetry, StatisticsRetry.Download));
        var runnerUpStats = db.MemberPointStats.Where(x => x.PlayerId == runnerUp.PlayerId && x.CategoryId == null);
        (await runnerUpStats.SingleAsync()).Points.Should().Be(125);

        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var firstProvider = Services(database, new PauseBeforeAdvisoryLock(reached, resume.Task), http);
        await using var firstScope = firstProvider.CreateAsyncScope();
        var firstRepair = firstScope.ServiceProvider.GetRequiredService<RetryBeatLeaderScoreStatisticsJob>()
            .DoWorkAsync(CancellationToken.None);
        try
        {
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
            // Fail the other worker after it publishes the new benchmark but before it can update the runner-up.
            await db.Database.ExecuteSqlRawAsync("""
                                                 ALTER TABLE "RankedScores" ADD CONSTRAINT stop_runner_up CHECK ("PlayerId" <> 2 OR "RawPoints" <> 120)
                                                 """);
            await scope.ServiceProvider.GetRequiredService<RetryBeatLeaderScoreStatisticsJob>()
                .DoWorkAsync(CancellationToken.None);
            (await db.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Contain(0.9d);
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "RankedScores" DROP CONSTRAINT stop_runner_up""");
        }
        finally
        {
            resume.TrySetResult();
            await firstRepair;
        }

        (await leaderScore.SingleAsync()).StatisticsRetry.Should().Be(StatisticsRetry.RebuildMapRankings);
        (await runnerUpStats.SingleAsync()).Points.Should().Be(125);
        queries.Reset();
        await using var retry = provider.CreateAsyncScope();
        await retry.ServiceProvider.GetRequiredService<RetryBeatLeaderScoreStatisticsJob>()
            .DoWorkAsync(CancellationToken.None);

        ((float)(await db.PointGivingRankedScores.SingleAsync(x => x.PlayerId == runnerUp.PlayerId && x.IsSelected))
                .RawPoints)
            .Should().Be(120);
        (await runnerUpStats.SingleAsync()).Points.Should().Be(120);
        queries.PointStatUpdates.Should().Be(1);
        queries.AchievementDefinitionReads.Should().Be(1);
        (await db.BeatLeaderScores.AnyAsync(x => x.StatisticsRetry.HasValue)).Should().BeFalse();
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

        var queries = new StatsQueries();
        await using var provider = Services(database, queries);
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
            .RecalculatePlayerScoresAsync(new PlayerId(1), CancellationToken.None);

        (await database.Context.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
        queries.PointSettingsRead.Should().NotBeNull()
            .And.NotContain("CurveSettings_")
            .And.NotContain("ModifierValues_");
    }
}
