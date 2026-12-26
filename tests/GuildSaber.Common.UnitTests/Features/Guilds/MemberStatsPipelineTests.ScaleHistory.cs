using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static async Task MeasureScaleHistoryAsync(PointCurveTestDatabase database)
    {
        var db = database.Context;
        var player = new PlayerId(ScaleMembers + 1);
        var linked = IngestionAccount(player.Value);

        await database.AddPlayerAsync(player.Value);
        await db.Players
            .Where(x => x.Id == player)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked));

        var ssPlayer = new PlayerId(ScaleMembers + 2);
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;

        await database.AddPlayerAsync(ssPlayer.Value);
        await db.Players
            .Where(x => x.Id == ssPlayer)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

        // Offset the ranked maps to keep the two leaderboards independent. Link provider IDs before timing.
        var ssMaps = Enumerable.Range(0, 1_000).Select(i => HistoryDifficulty(i) + 8).ToArray();

        await db.Database.ExecuteSqlAsync($"""
                                           UPDATE "SongDifficulties" SET "SSLeaderboardId" = "Id"::integer WHERE "Id" = ANY({ssMaps})
                                           """);

        using var http = await ScaleHistoryClientAsync(linked, native, ssMaps);
        var commands = new CommandCounter();

        // Drain work from both queues, including any follow-up jobs scheduled while draining.
        var queue = new CurveQueue();
        await using var provider = Services(database, commands, http, queue, queue);
        await using var scope = provider.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();

        foreach (var label in new[] { "new", "repeat" })
            await MeasureEditAsync($"Scale BeatLeader history {label} (1,000 plays)", commands,
                () => history.ImportBeatLeaderScoresAsync(player, linked, default), queue.DrainAsync,
                () => VerifyAsync(player, 1_000, 200));

        foreach (var label in new[] { "new", "repeat" })
            await MeasureEditAsync($"Scale ScoreSaber history {label} (1,000 plays)", commands,
                () => history.ImportScoreSaberScoresAsync(ssPlayer, native, default), queue.DrainAsync,
                () => VerifyAsync(ssPlayer, 1_000, 200));

        await MeasureEditAsync("Scale stored recalculation (1,000 plays)", commands,
            () => history.RecalculatePlayerScoresAsync(player, default), queue.DrainAsync,
            () => VerifyAsync(player, 1_000, 200));

        var statistics = (await db.BeatLeaderScores.FirstAsync(x => x.PlayerId == player)).Statistics;
        var live = Enumerable.Range(0, 20).Select(i => new BeatLeaderScore
        {
            PlayerId = player, BeatLeaderScoreId = BeatLeaderScoreId.TryCreate(1_001 + i).Value,
            SongDifficultyId = new SongDifficultyId(i < 4 ? 23 + i : ScaleMaps + 1_001 + i),
            SetAt = _ingestionTime.AddSeconds(1_001 + i), Statistics = statistics,
            BaseScore = BaseScore.TryCreate(900).Value, Modifiers = default, BadCuts = 0, MissedNotes = 0,
            IsFullCombo = false, MaxCombo = 1
        }).ToArray();

        await MeasureEditAsync("Scale live ranked (4 plays)", commands,
            () => ImportLiveAsync(live[..4]), queue.DrainAsync, () => VerifyAsync(player, 1_004, 204));
        await MeasureEditAsync("Scale live unranked (16 plays)", commands,
            () => ImportLiveAsync(live[4..]), queue.DrainAsync, () => VerifyAsync(player, 1_020, 204));

        async Task ImportLiveAsync(BeatLeaderScore[] plays)
        {
            foreach (var play in plays)
                await scores.ImportLiveAsync(play, linked.PlatformAccountId, default);
        }

        async Task VerifyAsync(PlayerId id, int plays, int passes)
        {
            var type = id == player ? AbstractScore.EScoreType.BeatLeader : AbstractScore.EScoreType.ScoreSaber;
            var stored = db.Scores.Where(x => x.PlayerId == id);

            (await stored.CountAsync()).Should().Be(plays);
            (await stored.CountAsync(x =>
                    x.Type == type && x.Statistics != null && x.Statistics.WinTracker.TotalScore == 900))
                .Should().Be(plays);
            if (id == player)
                (await db.BeatLeaderScores.AnyAsync(x => x.PlayerId == id && x.StatisticsRetry != null))
                    .Should().BeFalse();

            var ranked = await db.PointGivingRankedScores.Where(x => x.PlayerId == id).ToArrayAsync();

            ranked.Should().HaveCount(2 * passes).And.OnlyContain(x =>
                x.IsSelected && x.Rank == 1 && x.RawPoints == 122.5f);

            var totals = await db.MemberPointStats.Where(x => x.PlayerId == id).ToArrayAsync();

            totals.Should().HaveCount(10);
            foreach (var total in totals)
            {
                var count = total.CategoryId is null ? passes : passes / 4;
                var expected = total.PointId == _point ? 122.5 * count : 122.5 * (1 - Math.Pow(0.95, count)) / 0.05;

                total.PassCount.Should().Be(count);
                total.Points.Should().BeApproximately((float)expected, 0.001f);
            }

            var progress = await db.MemberAchievementStats
                .Where(x => x.PlayerId == id)
                .ToArrayAsync();

            progress.Should().HaveCount(2 * BenchmarkLevels).And.OnlyContain(x => x.IsEarned);
            progress.Count(x => x.PassCount.HasValue).Should().Be(BenchmarkLevels);
            progress.Sum(x => x.PassCount).Should().Be(passes);
            (await db.ContextMembers.SingleAsync(x => x.PlayerId == id)).Xp
                .Should().Be(Xp.TryCreate(2.5f * passes + 5 * BenchmarkLevels).Value);
            var balances = await db.MemberCategoryXp.Where(x => x.PlayerId == id).ToArrayAsync();

            balances.Should().HaveCount(4).And.OnlyContain(x => x.Xp == Xp.TryCreate(2.5f * passes / 4).Value);
        }
    }

    // Every fifth play is ranked. Spread them across all 16 pools and evenly among the four categories.
    private static int HistoryDifficulty(int i)
    {
        var index = i / 5;

        return i % 5 == 0 ? 3 + 50 * index + index % 4 : ScaleMaps + i;
    }

    private static async Task<HttpClient> ScaleHistoryClientAsync(
        BeatLeaderId account, ScoreSaberNativeId native, int[] ssMaps)
    {
        var pages = Enumerable.Range(0, 1_000)
            .Select(i => PlayerScore(account, BLLeaderboardId.TryCreate($"map{HistoryDifficulty(i)}").Value,
                    _ingestionTime.AddSeconds(i), i + 1, 900, 1) with
                {
                    Accuracy = 0.9f
                })
            .Chunk(100)
            .Select((data, i) => JsonSerializer.SerializeToUtf8Bytes(new
            {
                metadata = new { itemsPerPage = 100, page = i + 1, total = 1_000 }, data
            }, JsonSerializerOptions.Web))
            .ToArray();

        var ssPages = ssMaps.Select((map, i) =>
            {
                var (leaderboard, score, _) = LiveScore(ssMaps.Length - i, native, PlayOutcome.Clear);
                var id = SSLeaderboardId.TryCreate(map).Value;

                return new PlayerScore(score with { Accuracy = 0.9, ModifiedScore = 900, UnmodifiedScore = 900 },
                    leaderboard with
                    {
                        Id = id, Difficulty = leaderboard.Difficulty with { Id = id },
                        Map = leaderboard.Map with { Id = map, Hash = map.ToString("X40") }
                    });
            })
            .Chunk(100)
            .Select((data, i) => JsonSerializer.SerializeToUtf8Bytes(
                new ScoreCollection<PlayerScore>(data, new PaginationMetadata(i + 1, 100, ssMaps.Length, 10)),
                JsonSerializerOptions.Web))
            .ToArray();

        // Build payloads before timing. ScoreSaber can reuse stored pause statistics on the repeat import.
        var graph = Enumerable.Range(0, 128).Select(i => 0.9 - (127 - i) / 10_000d).ToArray();
        var ssStatistics = JsonSerializer.SerializeToUtf8Bytes(CreateScoreSaberStatistics(1, 1.5) with
        {
            TotalScore = 900, FcAcc = 0.9, ScoreGraph = graph
        }, JsonSerializerOptions.Web);
        using var template = ScoreStatisticsResponse();
        var stats = JsonNode.Parse(await template.Content.ReadAsStringAsync())!;

        stats["winTracker"]!["totalScore"] = 900;
        stats["accuracyTracker"]!["leftAverageCut"] = new JsonArray(65, 27, 11);
        stats["accuracyTracker"]!["rightAverageCut"] = new JsonArray(65, 27, 11);
        stats["accuracyTracker"]!["gridAcc"] = JsonSerializer.SerializeToNode(Enumerable.Repeat(103, 12));
        stats["scoreGraphTracker"]!["graph"] = JsonSerializer.SerializeToNode(graph);
        var statistics = JsonSerializer.SerializeToUtf8Bytes(stats);

        return new HttpClient(new ScoreHandler((uri, _) => Task.FromResult(Respond(uri))))
        {
            BaseAddress = new Uri("https://scores.test/")
        };

        HttpResponseMessage Respond(Uri uri)
        {
            if (uri.Host == "cdn.scorestats.beatleader.com")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(statistics) };
            if (uri.AbsolutePath.StartsWith("/api/v2/scores/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ssStatistics) };

            var query = HttpUtility.ParseQueryString(uri.Query);
            var selected = uri.AbsolutePath switch
            {
                var path when path == $"/player/{account}/scores" && query["count"] == "100" => pages,
                var path when path == $"/api/v2/players/{native}/scores" && query["limit"] == "100" => ssPages,
                _ => null
            };

            if (selected is null || !int.TryParse(query["page"], out var page) || page < 1 || page > selected.Length)
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(selected[page - 1]) };
        }
    }
}