using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Http;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Features.Scores.Workers;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Mappers.ScoreSaber;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Color = System.Drawing.Color;
using EInvalidReason = GuildSaber.Database.Models.Server.RankedScores.InvalidRankedScore.EInvalidReason;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task ScoreSaberScoreSyncWorker_ShouldRankARepeatedNonPersonalBestClearOnlyOnce()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));
        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.MaxPauseDurationSec, 2f));
        db.Achievements.Add(new DiffStarAchievement(default, new ContextId(2),
            new AchievementInfo("One pass", Color.White), default, default, DifficultyStar.CreateUnsafe(0), 1));
        await db.SaveChangesAsync();

        var unknown = LiveScore(101, ScoreSaberId.TryCreate(SteamId.MinValue).Value, PlayOutcome.Clear);
        var failed = LiveScore(102, native, PlayOutcome.Fail);
        var clear = LiveScore(103, native, PlayOutcome.Clear);
        var mismatched = LiveScore(104, native, PlayOutcome.Clear);
        var requests = new List<string>();
        using var http = new HttpClient(new ScoreHandler((uri, _) =>
        {
            requests.Add(uri.AbsolutePath);

            var details = uri.AbsolutePath switch
            {
                "/api/v2/scores/102" => failed,
                "/api/v2/scores/103" => clear,
                "/api/v2/scores/104" => mismatched with
                {
                    Score = mismatched.Score with { Player = unknown.Score.Player }
                },
                _ => throw new InvalidOperationException(uri.AbsolutePath)
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(details)
            });
        })) { BaseAddress = new Uri("https://scoresaber.test/") };

        var builder = WebApplication.CreateBuilder();

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        await using var app = builder.Build();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        app.UseWebSockets();
        app.MapGet("/ws", async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();

            foreach (var details in new[] { unknown, failed, mismatched, clear, clear })
                await socket.SendAsync(ScoreEvent(details).AsMemory(), WebSocketMessageType.Text, true,
                    context.RequestAborted);

            // The worker acknowledges the close frame after processing all preceding scores.
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
            completed.TrySetResult();
        });
        await app.StartAsync();

        var uri = new UriBuilder(app.Urls.Single()) { Scheme = "ws" }.Uri;
        await using var stream = new ScoreSaberSocketStream(uri);
        await using var provider = Services(database, new StatsQueries(), http);
        using var worker = new ScoreSaberScoreSyncWorker(new ScoreSaberApi(http), stream,
            provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<ScoreSaberScoreSyncWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);

        try
        {
            var finished = await Task.WhenAny(completed.Task, worker.ExecuteTask!).WaitAsync(TimeSpan.FromSeconds(30));

            await finished;
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        requests.Should().Equal("/api/v2/scores/102", "/api/v2/scores/104", "/api/v2/scores/103", "/api/v2/scores/103");

        var stored = await db.ScoreSaberScores.SingleAsync();
        var ranked = await db.ValidRankedScores.SingleAsync();

        stored.ScoreSaberScoreId.Should().Be(clear.Score.Id);
        stored.HasReplay.Should().BeTrue();
        stored.SetAt.Should().Be(clear.Score.CreatedAt);
        (stored.Statistics?.WinTracker.PauseStatistics).Should().Be(new PauseStatistics(1, 1.5f));
        stored.Statistics!.AccuracyTracker.AccuracyGrid.Should().Equal(9, 10, 11, 12, 5, 6, 7, 8, 1, 2, 3, 4);
        stored.Statistics.ScoreGraphTracker.Graph.Should().Equal(0.6f, 0.8f);
        ranked.ScoreId.Should().Be(stored.Id);
        ranked.IsSelected.Should().BeTrue();
        ranked.Rank.Should().Be(1);
        (await db.MemberPointStats.SingleAsync()).PassCount.Should().Be(1);
        (await db.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
    }

    [Test]
    public async Task ScoreSaberHistory_ShouldFetchStatisticsForMatchingClearsEvenWithoutAReplay()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        var (leaderboard, score, statistics) = LiveScore(111, native, PlayOutcome.Clear);
        var clear = score with { HasReplay = false };
        var personalBest = clear with
        {
            Id = ScoreSaberScoreId.TryCreate(112).Value, PersonalBest = true,
            CreatedAt = clear.CreatedAt.AddMinutes(1).ToOffset(TimeSpan.FromHours(2))
        };
        var unavailable = LiveScore(113, native, PlayOutcome.Clear).Score;
        var other = leaderboard with
        {
            Id = SSLeaderboardId.TryCreate(456).Value, Map = leaderboard.Map with { Hash = new string('b', 40) }
        };
        var page = new ScoreCollection<PlayerScore>(
            [
                new PlayerScore(clear, leaderboard),
                new PlayerScore(personalBest, leaderboard),
                new PlayerScore(unavailable, leaderboard),
                new PlayerScore(LiveScore(114, native, PlayOutcome.Clear).Score, other),
                new PlayerScore(LiveScore(115, native, PlayOutcome.Fail).Score, leaderboard),
                new PlayerScore(LiveScore(116, native, PlayOutcome.Quit).Score, leaderboard),
                new PlayerScore(LiveScore(117, native, PlayOutcome.Restart).Score, leaderboard)
            ],
            new PaginationMetadata(1, 100, 7, 1));
        var requests = new List<Uri>();
        using var http = new HttpClient(new ScoreHandler((uri, _) =>
        {
            requests.Add(uri);

            return Task.FromResult(uri.AbsolutePath switch
            {
                var path when path == $"/api/v2/players/{native}/scores"
                    => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(page) },
                "/api/v2/scores/111/stats"
                    => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(statistics) },
                "/api/v2/scores/112/stats" => new HttpResponseMessage(HttpStatusCode.NotFound),
                _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            });
        })) { BaseAddress = new Uri("https://scoresaber.test/") };

        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await pipeline.ImportScoreSaberScoresAsync(new PlayerId(1), native, CancellationToken.None);

        requests[0].Query.Should().Contain("personalBest=all");
        requests.Select(x => x.AbsolutePath).Should().Equal(
            $"/api/v2/players/{native}/scores", "/api/v2/scores/111/stats",
            "/api/v2/scores/112/stats", "/api/v2/scores/113/stats");

        requests.Clear();
        await pipeline.ImportScoreSaberScoresAsync(new PlayerId(1), native, CancellationToken.None);

        requests.Select(x => x.AbsolutePath).Should().Equal(
            $"/api/v2/players/{native}/scores", "/api/v2/scores/112/stats", "/api/v2/scores/113/stats");

        var responses = await db.Scores
            .Select(x => x.Map())
            .ToArrayAsync();
        var stored = responses
            .Cast<ScoreResponses.Score.ScoreSaberScore>()
            .ToDictionary(x => x.ScoreSaberScoreId);

        stored.Should().HaveCount(3);
        stored[clear.Id].HasReplay.Should().BeFalse();
        stored[clear.Id].PauseStatistics.Should().Be(new ScoreResponses.PauseStatistics(1, 1.5f));
        stored[personalBest.Id].SetAt.Should().Be(personalBest.CreatedAt.ToUniversalTime());
        stored[personalBest.Id].HasStatistics.Should().BeFalse();
        stored[unavailable.Id].HasReplay.Should().BeTrue();
        stored[unavailable.Id].HasStatistics.Should().BeFalse();
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task ScoreSaberHistory_ShouldOverlapStatisticsAndKeepRepeatedPlaysInOrder(bool cancel, bool deferRanks)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        var (leaderboard, first, statistics) = LiveScore(101, native, PlayOutcome.Clear);
        var plays = Enumerable.Range(101, 10)
            .Select(id => new PlayerScore(LiveScore(id, native, PlayOutcome.Clear).Score, leaderboard))
            .ToList();

        plays.Insert(1, new PlayerScore(first with { MaxCombo = 8 }, leaderboard));
        var page = new ScoreCollection<PlayerScore>([.. plays], new PaginationMetadata(1, 100, plays.Count, 1));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        using var http = new HttpClient(new ScoreHandler(async (uri, token) =>
        {
            if (uri.AbsolutePath == $"/api/v2/players/{native}/scores")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(page) };

            var request = Interlocked.Increment(ref requests);

            if (request == 10)
            {
                if (cancel) await cancellation.CancelAsync();
                release.TrySetResult();
            }

            // The repeated play finishes before the original, which waits for the full batch.
            if (request != 2) await release.Task.WaitAsync(token);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(statistics) };
        })) { BaseAddress = new Uri("https://scoresaber.test/") };

        await using var provider = Services(database, new StatsQueries(), http, deferHistoryRanks: deferRanks);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
        var player = new PlayerId(1);

        if (cancel)
        {
            await pipeline.Invoking(x => x.ImportScoreSaberScoresAsync(player, native, cancellation.Token))
                .Should().ThrowAsync<OperationCanceledException>();

            requests.Should().Be(10);
            (await db.ScoreSaberScores.AnyAsync(CancellationToken.None)).Should().BeFalse();
            return;
        }

        await pipeline.ImportScoreSaberScoresAsync(player, native, cancellation.Token);

        requests.Should().Be(11);
        (await db.ScoreSaberScores.CountAsync(cancellation.Token)).Should().Be(10);
        (await db.ScoreSaberScores.SingleAsync(x => x.ScoreSaberScoreId == first.Id, cancellation.Token))
            .MaxCombo.Should().Be(8);
        (await db.MemberPointStats.SingleAsync(cancellation.Token)).PassCount.Should().Be(1);
        (await db.PendingMapRanks.AnyAsync(cancellation.Token)).Should().Be(deferRanks);
        if (deferRanks) await PendingMapRankPipeline.DrainAsync(db, cancellation.Token);

        (await db.PointGivingRankedScores.SingleAsync(x => x.IsSelected, cancellation.Token)).Rank.Should().Be(1);
    }

    [Test]
    public async Task ScoreSaberImport_ShouldKeepALateReplayAcrossStatisticsRefreshes()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var provider = Services(database, new StatsQueries());
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var details = LiveScore(107, native, PlayOutcome.Clear);
        var withoutReplay = details.Score with { HasReplay = false };

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        await ImportScoreSaberAsync(provider, withoutReplay, details.ScoreStats);
        await ImportScoreSaberAsync(provider, details.Score, null);

        var updated = await db.ScoreSaberScores.SingleAsync();

        updated.HasReplay.Should().BeTrue();
        updated.Statistics!.WinTracker.PauseStatistics.Should().Be(new PauseStatistics(1, 1.5f));

        await ImportScoreSaberAsync(provider, withoutReplay, CreateScoreSaberStatistics(0, 0));

        var refreshed = await db.ScoreSaberScores.SingleAsync();

        refreshed.Id.Should().Be(updated.Id);
        refreshed.HasReplay.Should().BeTrue();
        refreshed.Statistics!.WinTracker.PauseStatistics.Should().Be(new PauseStatistics(0, 0));
    }

    [Test]
    [Arguments(false, 0, 0.0)]
    [Arguments(true, 1, 2.5)]
    public async Task ScoreSaberImport_ShouldKeepKnownPausesAcrossRefreshes(
        bool hasStatistics, int count, double seconds)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var provider = Services(database, new StatsQueries());
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var score = LiveScore(104, native, PlayOutcome.Clear).Score;

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));
        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.MaxPauseDurationSec, 2f));

        await ImportScoreSaberAsync(provider, score, hasStatistics ? CreateScoreSaberStatistics(null, null) : null);
        (await db.InvalidRankedScores.SingleAsync()).InvalidReason.Should().Be(EInvalidReason.MissingPauseStatistics);

        await ImportScoreSaberAsync(provider, score, CreateScoreSaberStatistics(count, seconds));
        await ImportScoreSaberAsync(provider, score, null);
        await ImportScoreSaberAsync(provider, score, CreateScoreSaberStatistics(null, null));

        var stored = await db.ScoreSaberScores.SingleAsync();

        (stored.Statistics?.WinTracker.PauseStatistics).Should().Be(new PauseStatistics(count, (float)seconds));

        if (seconds > 2)
            (await db.InvalidRankedScores.SingleAsync()).InvalidReason.Should().Be(EInvalidReason.PausedTooMuch);
        else
            (await db.ValidRankedScores.SingleAsync()).ScoreId.Should().Be(stored.Id);
    }

    [Test]
    public async Task ScoreSaberImport_ShouldWaitForTheSamePlayBeforeCheckingForDuplicates()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var provider = Services(database, new StatsQueries());
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var details = LiveScore(105, native, PlayOutcome.Clear);

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var transaction = await db.Database.BeginTransactionAsync(timeout.Token);

        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(2, {(int)details.Score.Id})", timeout.Token);

        var import = ImportScoreSaberAsync(provider, details.Score, null);

        try
        {
            await PostgresTestServer.WaitForBlockedCommandAsync(db, import, timeout.Token);
            import.IsCompleted.Should().BeFalse();
        }
        finally
        {
            await transaction.RollbackAsync();
        }

        await import;
    }

    [Test]
    public async Task ScoreSaberImport_ShouldStoreOnePlay_WhenLiveAndHistoricalImportsOverlap()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var provider = Services(database, new StatsQueries());
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var details = LiveScore(105, native, PlayOutcome.Clear);

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        await Task.WhenAll(
            ImportScoreSaberAsync(provider, details.Score, null),
            ImportScoreSaberAsync(provider, details.Score, details.ScoreStats));

        var stored = await db.ScoreSaberScores.SingleAsync();

        (stored.Statistics?.WinTracker.PauseStatistics).Should().Be(new PauseStatistics(1, 1.5f));
        (await db.ValidRankedScores.SingleAsync()).ScoreId.Should().Be(stored.Id);
    }

    [Test]
    public async Task ScoreSaberImport_ShouldKeepStatisticsAddedBetweenSavingAndRanking()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var details = LiveScore(106, native, PlayOutcome.Clear);

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));
        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.MaxPauseDurationSec, 2f));

        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var beforeRanking = new PauseBeforeAdvisoryLock(reached, resume.Task, "pg_advisory_xact_lock_shared");
        await using var history = Services(database, beforeRanking);
        await using var live = Services(database, new StatsQueries());
        var import = ImportScoreSaberAsync(history, details.Score, null);

        try
        {
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await ImportScoreSaberAsync(live, details.Score, details.ScoreStats);
        }
        finally
        {
            resume.TrySetResult();
        }

        await import;

        var stored = await db.ScoreSaberScores.SingleAsync();

        (stored.Statistics?.WinTracker.PauseStatistics).Should().Be(new PauseStatistics(1, 1.5f));
        (await db.ValidRankedScores.SingleAsync()).ScoreId.Should().Be(stored.Id);
    }

    private static async Task ImportScoreSaberAsync(IServiceProvider provider, Score score, ScoreStats? statistics)
    {
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var hmd = scope.ServiceProvider.GetRequiredService<HmdResolverService>();
        var controller = scope.ServiceProvider.GetRequiredService<ControllerResolverService>();
        var play = await score.MapAsync(new PlayerId(1), new SongDifficultyId(1), statistics,
            hmd.ResolveHmdIdAsync, controller.ResolveControllerIdAsync, CancellationToken.None);

        await pipeline.ImportAsync(play, score.Player.Id.PlatformAccountId, CancellationToken.None);
    }

    private static byte[] ScoreEvent(ScoreDetails details)
    {
        var (leaderboard, score, _) = details;
        var message = new ScoreSocketMessage(
            new SocketScore(score.Id, new SocketPlayer(score.Player.Id), score.UnmodifiedScore, score.CreatedAt),
            new SocketLeaderboard(leaderboard.Id, leaderboard.Map.Hash,
                new SocketDifficulty(leaderboard.Difficulty.EDifficulty, leaderboard.Difficulty.GameMode)));

        return JsonSerializer.SerializeToUtf8Bytes<SocketCommand>(new ScoreCommand(message), JsonSerializerOptions.Web);
    }

    private static ScoreDetails LiveScore(int id, ScoreSaberId playerId, PlayOutcome outcome)
    {
        var createdAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var leaderboardId = SSLeaderboardId.TryCreate(123).Value;
        var leaderboard = new Leaderboard(createdAt, 1,
            new Difficulty(leaderboardId, EDifficulty.ExpertPlus, SSGameMode.TryCreate("SoloStandard").Value,
                "_ExpertPlus_SoloStandard"), leaderboardId,
            new Map(1, new string('a', 40), null, "Test", "", "Artist", "Mapper", 120, "", false), 1000,
            new Realm(0, "Default", LeaderboardStatus.Unranked, false, 0, null, null, null), 1);
        var player = new Player(playerId, "Player", "Player", "FR", null, "", 0, 0);
        var score = new Score(0.8, 0, createdAt.AddMinutes(id), null, true, true, ScoreSaberScoreId.TryCreate(id).Value,
            null, 10, 0, 800, [], false, player, outcome, null, 0, 0, 800, null, 0);

        return new ScoreDetails(leaderboard, score,
            outcome == PlayOutcome.Clear ? CreateScoreSaberStatistics(1, 1.5) : null);
    }

    private static ScoreStats CreateScoreSaberStatistics(int? pauseCount, double? pauseSeconds) => new(
        TotalScore: 800, MaxScore: 1000, Passed: true, FailTime: 0, EndTime: 10, MaxCombo: 10, Max115Streak: 3,
        FcAcc: 0.8, AccLeft: 92, AccRight: 92, LeftPreswing: 1, RightPreswing: 1, LeftPostswing: 1, RightPostswing: 1,
        LeftTimeDependence: 0, RightTimeDependence: 0, LeftTiming: 0, RightTiming: 0,
        LeftAverageCut: [60, 25, 7], RightAverageCut: [60, 25, 7],
        LeftMiss: 0, RightMiss: 0, LeftBadCuts: 0, RightBadCuts: 0, LeftBombs: 0, RightBombs: 0,
        LeftSaberHitOffset: 0, RightSaberHitOffset: 0, NoteSpawnOffset: 0, AverageHeight: 1.7,
        AverageHeadPosition: new HeadPosition(0, 1.7, 0), ScoreGraph: [0.6, 0.8],
        GridCutDetails: new GridCutDetails(Enumerable.Range(1, 12)
            .Select(value => new GridCell(1, value, [], []))
            .ToArray(), []),
        HandSummary: [], AccuracyDistribution: new AccuracyDistribution(0, 0, [], [], [], [], []),
        AccuracyTimeline: new AccuracyTimeline([], new AccuracyTimelineData([], []), new AccuracyTimelineData([], []),
            new AccuracyTimelineData([], [])),
        UnderswingStats: new UnderswingStats(0, 0, 0, 0, 0, 0, 0, 0),
        PauseCount: pauseCount, PauseTotalDurationSeconds: pauseSeconds);
}