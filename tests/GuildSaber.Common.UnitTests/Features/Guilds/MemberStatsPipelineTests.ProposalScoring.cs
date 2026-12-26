using System.Data.Common;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.MapRequests.Services;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Color = System.Drawing.Color;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;
using LeaderboardResponse = GuildSaber.Common.Services.BeatLeader.Models.Responses.LeaderboardResponse;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static HttpClient LeaderboardClient(LeaderboardResponse page)
        => new(new ScoreHandler((uri, _) =>
        {
            if (uri.Host == "cdn.scorestats.beatleader.com") return Task.FromResult(ScoreStatisticsResponse());

            return Task.FromResult(uri.Query.StartsWith("?page=1&", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(page) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        })) { BaseAddress = new Uri("https://beatleader.test/") };

    [Test]
    public async Task SyncedRevision_ShouldRankStoredPlaysInBothContextsWhenLeaderboardImportThrows()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;

        await PointCurveTestDatabase.AddMapsAsync(db, 1, unranked: 1);

        var map = await db.RankedMaps.SingleAsync();
        var version = await db.MapVersions.SingleAsync();
        var target = new ContextId(3);
        var player = new PlayerId(1);
        var linked = IngestionAccount(1);

        await db.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked));
        db.AddRange(
            new Context
            {
                Id = target, GuildId = map.GuildId, Info = new ContextInfo("Target", ""),
                Points = [await db.Points.AsTracking().SingleAsync()]
            },
            new ContextMember { ContextId = target, GuildId = map.GuildId, PlayerId = player });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await ResetSeededRankingSequencesAsync(db);

        var leaderboard = BLLeaderboardId.TryCreate("map2").Value;
        var malformed = PlayerScore(linked, leaderboard, _ingestionTime, 102, 900, 1) with { Modifiers = null! };
        var page = new LeaderboardResponse
        {
            Id = leaderboard, Song = null, Difficulty = null, LeaderboardGroup = null, Scores = [malformed], Plays = 1
        };
        using var http = LeaderboardClient(page);
        var queue = new CurveQueue();
        await using var provider = Services(database, new StatsQueries(), http, queue: queue);
        await using var scope = provider.CreateAsyncScope();
        var copy = scope.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>();

        (await copy.ExecuteAsync(map.ContextId, target, player, default)).IsSuccess.Should().BeTrue();

        var play = await database.AddScoreAsync(101, 800);
        var revision = new SubmittedProposal
        {
            ThreadId = map.ThreadId, AuthorId = player, CreatedAt = play.SetAt, SubmittedAt = play.SetAt,
            Change = new MapProposalChange.Rank
            {
                Requirements = map.Requirements,
                Rating = new MapProposalRating { AccStar = map.Rating.AccStar, DiffStar = map.Rating.DiffStar },
                MapVersions =
                [
                    new MapProposalVersion
                    {
                        SongDifficultyId = version.SongDifficultyId, PlayModeId = version.PlayModeId,
                        PlayModeName = "Standard"
                    },
                    new MapProposalVersion
                    {
                        SongDifficultyId = new SongDifficultyId(2), PlayModeId = version.PlayModeId,
                        PlayModeName = "Standard", Order = 1
                    }
                ]
            }
        };

        db.AddRange(revision, new ContextSync
        {
            GuildId = map.GuildId, SourceContextId = map.ContextId, TargetContextId = target
        });
        await db.SaveChangesAsync();

        var review = scope.ServiceProvider.GetRequiredService<MapProposalReviewService>();

        (await review.AcceptAsync(map.ContextId, revision.Id, player, bypassVoteRequirements: true))
            .Should().BeOfType<MapProposalReviewService.ReviewResponse.Accepted>();
        await queue.Invoking(x => x.DrainAsync()).Should().ThrowAsync<Exception>();

        var contexts = await db.PointGivingRankedScores
            .Where(x => x.IsSelected && x.ScoreId == play.Id)
            .Select(x => x.ContextId)
            .ToArrayAsync();

        contexts.Should().BeEquivalentTo([map.ContextId, target]);
        (await db.MemberPointStats.ToArrayAsync()).Should().HaveCount(2)
            .And.OnlyContain(x => x.PassCount == 1 && x.Points == 120);
    }

    [Test]
    public async Task ProposalApplication_ShouldRankStoredAndLaterPlaysWhenBeatLeaderReturnsABadTimestamp()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await SeedIngestionAsync(database, 1, 2);
        await database.AddScoreAsync(101, 800);

        var leaderboard = BLLeaderboardId.TryCreate("map1").Value;
        var malformed = PlayerScore(IngestionAccount(1), leaderboard, _ingestionTime, 102, 900, 1) with
        {
            TimeSet = "bad"
        };
        var outOfRange = PlayerScore(IngestionAccount(1), leaderboard, _ingestionTime, 103, 900, 1) with
        {
            TimeSet = (DateTimeOffset.MaxValue.ToUnixTimeSeconds() + 1).ToString()
        };
        var valid = PlayerScore(IngestionAccount(2), leaderboard, _ingestionTime, 104, 700, 1);
        var page = new LeaderboardResponse
        {
            Id = leaderboard, Song = null, Difficulty = null, LeaderboardGroup = null,
            Scores = [malformed, outOfRange, valid], Plays = 3
        };

        using var http = LeaderboardClient(page);
        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>()
            .ExecuteAsync(_map, [new SongDifficultyId(1)]);

        await VerifyIngestionAsync(database.Context, new PlayerId(1), 1, 120);
        await VerifyIngestionAsync(database.Context, new PlayerId(2), 1, 117.5, 2);
    }

    [Test]
    public async Task ProposalApplication_ShouldNotSaveARolledBackLeaderboardPlayWhileRankingStoredPlays()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await SeedIngestionAsync(database, 1, 1);
        await database.AddScoreAsync(101, 800);

        var leaderboard = BLLeaderboardId.TryCreate("map1").Value;
        var incoming = PlayerScore(IngestionAccount(1), leaderboard, _ingestionTime, 102, 900, 1);
        var failure = new FailFirstScoreInsert();
        using var http = LeaderboardClient(new LeaderboardResponse
        {
            Id = leaderboard, Song = null, Difficulty = null, LeaderboardGroup = null, Scores = [incoming], Plays = 1
        });
        await using var provider = Services(database, failure, http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>();

        await pipeline.Invoking(x => x.ExecuteAsync(_map, [new SongDifficultyId(1)]))
            .Should().ThrowAsync<DbUpdateException>();

        failure.Attempts.Should().Be(1);
        await VerifyIngestionAsync(database.Context, new PlayerId(1), 1, 120);
    }

    [Test]
    public async Task ProposalApplication_ShouldDeriveCurvesFromStoredPlaysWithoutQueueingPerPlayRefreshes()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(1, 850);
        await database.AddScoreAsync(2, 900);
        await database.AddScoreAsync(3, 800, playerId: 2);
        await database.AddScoreAsync(4, 600, playerId: 2);

        var db = database.Context;
        var context = await db.Contexts.AsTracking().Include(x => x.Points).SingleAsync();
        var cap = context.Points.Single();
        var passXp = Xp.TryCreate(10).Value;

        context.Points.Add(new Point
        {
            GuildId = context.GuildId, Info = PointInfo.TryCreate("CPP", "Pass points").Value,
            CurveSettings = cap.CurveSettings with { AccuracyBonusRatio = 0, MapCurvePolicy = PointCurvePolicy.Shared }
        });
        cap.CurveSettings = cap.CurveSettings with
        {
            MapCurvePolicy = PointCurvePolicy.ScoreDerivedMapCurve,
            RunnerUpRewardFractions = [0.8]
        };
        db.Achievements.Add(new DiffStarAchievement(default, context.Id, new AchievementInfo("Pass XP", Color.White),
            default, default, DifficultyStar.CreateUnsafe(0), 1) { PerPassXp = passXp });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // The fixture rejects queued curve refreshes. The proposal derives benchmarks from the full player set.
        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>()
            .ExecuteAsync(_map, [new SongDifficultyId(1)]);

        (await db.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.9d, 0.8d);
        (await db.PointGivingRankedScores.CountAsync()).Should().Be(8);
        var stats = await db.MemberPointStats.OrderBy(x => x.PlayerId).ToArrayAsync();

        stats.Should().HaveCount(4).And.OnlyContain(x => x.PassCount == 1);
        stats.Where(x => x.PointId == _point).Select(x => x.Points).Should().Equal(125f, 120f);
        stats.Where(x => x.PointId != _point).Select(x => x.Points).Should().Equal(100f, 100f);
        (await db.ContextMembers.ToArrayAsync()).Should().HaveCount(2).And.OnlyContain(x => x.Xp == passXp);
    }

    [Test]
    public async Task ProposalApplication_ShouldStillRankDownloadedPlaysInOtherContexts()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await database.AddScoreAsync(101, 600);
        var db = database.Context;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var (leaderboard, score, statistics) = LiveScore(103, native, PlayOutcome.Clear);
        var player = new PlayerId(1);
        var target = new ContextId(3);
        var point = await db.Points.AsTracking().SingleAsync();

        await db.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));
        await db.SongDifficulties.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.SSLeaderboardId, leaderboard.Id));
        db.AddRange(
            new Context
            {
                Id = target, GuildId = point.GuildId, Info = new ContextInfo("Target", ""), Points = [point]
            },
            new ContextMember { ContextId = target, GuildId = point.GuildId, PlayerId = player });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await ResetSeededRankingSequencesAsync(db);

        var page = new ScoreCollection<Score>([score], new PaginationMetadata(1, 100, 1, 1));
        using var http = new HttpClient(new ScoreHandler((uri, _) => Task.FromResult(uri.AbsolutePath switch
        {
            "/api/v2/leaderboards/123/scores" => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(page)
            },
            "/api/v2/scores/103/stats" => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(statistics)
            },
            _ => throw new InvalidOperationException(uri.AbsolutePath)
        }))) { BaseAddress = new Uri("https://scoresaber.test/") };
        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var copy = scope.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>();

        (await copy.ExecuteAsync(new ContextId(2), target, player, CancellationToken.None)).IsSuccess.Should().BeTrue();
        await scope.ServiceProvider.GetRequiredService<ApplyMapProposalPipeline>()
            .ExecuteAsync(_map, [new SongDifficultyId(1)]);

        var imported = await db.ScoreSaberScores.SingleAsync();
        var selected = await db.PointGivingRankedScores.Where(x => x.IsSelected).ToArrayAsync();

        imported.ScoreSaberScoreId.Should().Be(score.Id);
        selected.Should().HaveCount(2).And.OnlyContain(x => x.ScoreId == imported.Id);
        selected.Select(x => x.ContextId).Should().BeEquivalentTo([new ContextId(2), target]);
        (await db.MemberPointStats.SingleAsync(x => x.ContextId == new ContextId(2))).Points.Should().Be(120);
    }

    private sealed class FailFirstScoreInsert : DbCommandInterceptor
    {
        public int Attempts { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO \"Scores\"", StringComparison.Ordinal) && ++Attempts == 1)
                throw new DbUpdateException("Simulated leaderboard play insert failure.");

            return ValueTask.FromResult(result);
        }
    }
}