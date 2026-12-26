using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.Responses;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task HistoryImport_ShouldRankEarlierPlaysBeforeReportingAMalformedTimestamp()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await SeedIngestionAsync(database, 1, 1);
        var player = new PlayerId(1);
        var linked = IngestionAccount(1);
        var leaderboard = BLLeaderboardId.TryCreate("map1").Value;
        var first = PlayerScore(linked, leaderboard, _ingestionTime, 101, 800, 1);
        var malformed = PlayerScore(linked, leaderboard, _ingestionTime, 102, 900, 2) with { TimeSet = "bad" };

        using var http = HistoryClient(first, malformed);
        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await pipeline.Invoking(x => x.ImportBeatLeaderScoresAsync(player, linked, CancellationToken.None))
            .Should().ThrowAsync<FormatException>();

        (await database.Context.BeatLeaderScores.SingleAsync()).BeatLeaderScoreId.Should().Be(first.Id);
        await VerifyIngestionAsync(database.Context, player, 1, 120);
    }

    [Test]
    public async Task HistoryImport_ShouldKeepBatchMatchingWithinTheTimestampRange()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var player = new PlayerId(1);
        var linked = IngestionAccount(1);

        await SeedIngestionAsync(database, 3, 1);

        using var http = HistoryClient(
            PlayerScore(linked, BLLeaderboardId.TryCreate("map1").Value, DateTimeOffset.MinValue, 101, 800, 1),
            PlayerScore(linked, BLLeaderboardId.TryCreate("map2").Value, _ingestionTime, 102, 800, 1),
            PlayerScore(linked, BLLeaderboardId.TryCreate("map3").Value, DateTimeOffset.MaxValue, 103, 800, 1));
        await using var provider = Services(database, new StatsQueries(), http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await pipeline.ImportBeatLeaderScoresAsync(player, linked, default);
        await pipeline.ImportBeatLeaderScoresAsync(player, linked, default);

        await VerifyIngestionAsync(database.Context, player, 3, 120);
    }

    private static HttpClient HistoryClient(params ScoreResponse[] scores)
        => new(new ScoreHandler((uri, _) =>
        {
            if (uri.Host == "cdn.scorestats.beatleader.com") return Task.FromResult(ScoreStatisticsResponse());
            if (!uri.Query.StartsWith("?page=1&", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    metadata = new { itemsPerPage = 100, page = 1, total = scores.Length }, data = scores
                })
            });
        })) { BaseAddress = new Uri("https://beatleader.test/") };
}