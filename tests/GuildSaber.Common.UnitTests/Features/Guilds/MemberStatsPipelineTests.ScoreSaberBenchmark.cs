using System.Diagnostics;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task BenchmarkScoreSaberIngestion()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        const int count = 100;
        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MinValue).Value;
        var player = new PlayerId(1);
        var statistics = CreateScoreSaberStatistics(1, 1.5);
        var plays = Enumerable.Range(1, count).Select(i =>
        {
            var (leaderboard, score, _) = LiveScore(i, native, PlayOutcome.Clear);

            return new PlayerScore(score, leaderboard with { Id = SSLeaderboardId.TryCreate(i).Value });
        }).ToArray();
        var page = new ScoreCollection<PlayerScore>(plays, new PaginationMetadata(1, count, count, 1));

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            await using var database = await PointCurveTestDatabase.CreateAsync(true);
            var db = database.Context;

            await SeedIngestionAsync(database, count, 1);
            await db.Players.ExecuteUpdateAsync(setters
                => setters.SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native));

            foreach (var difficulty in await db.SongDifficulties.AsTracking().ToArrayAsync())
                db.Entry(difficulty).Property(x => x.SSLeaderboardId).CurrentValue =
                    SSLeaderboardId.TryCreate((int)difficulty.Id.Value).Value;

            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var downloads = 0;
            using var http = new HttpClient(new ScoreHandler((uri, _) =>
            {
                if (uri.AbsolutePath == $"/api/v2/players/{native}/scores")
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = JsonContent.Create(page) });

                Interlocked.Increment(ref downloads);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = JsonContent.Create(statistics) });
            })) { BaseAddress = new Uri("https://scoresaber.test/") };
            var commands = new CommandCounter();
            await using var provider = Services(database, commands, http);
            await using var scope = provider.CreateAsyncScope();
            var history = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
            var timer = Stopwatch.StartNew();

            await history.ImportScoreSaberScoresAsync(player, native, default);
            timer.Stop();
            downloads.Should().Be(count);
            await VerifyIngestionAsync(db, player, count, 120);
            Console.WriteLine($"Ingestion {iteration} ScoreSaber: {timer.Elapsed.TotalMilliseconds:F1} ms, "
                              + $"{commands.Count} commands");
        }
    }
}