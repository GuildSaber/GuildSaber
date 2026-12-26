using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Workers;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task BenchmarkConcurrentHistoryIngestion()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_CONCURRENT_BENCHMARK") == "1",
            "Opt-in concurrent history imports");

        var players = Setting("PLAYERS", 100);
        var plays = Setting("PLAYS", 1_000);
        var groups = Setting("GROUPS", 1);
        var workers = Setting("WORKERS", Math.Min(8, players));
        var mode = Environment.GetEnvironmentVariable("GUILDSABER_CONCURRENT_RANKS") ?? "inline";

        if (mode is not ("inline" or "deferred" or "batch"))
            throw new ArgumentException("Expected inline, deferred or batch ranks.");

        var populated = Setting("EXISTING", 0) == 1;

        if (players < 1 || workers < 1 || plays < 5 || plays % 5 != 0 || groups < 1 || groups > players)
            throw new ArgumentException(
                "Use positive players and workers, plays divisible by five and 1 to PLAYERS map groups.");

        var workload = new ConcurrentHistories(players, plays, groups, populated);
        await using var database = await PointCurveTestDatabase.CreateAsync(true);

        await workload.SeedAsync(database);
        var fillFactor = Setting("FILLFACTOR", 0);

        if (fillFactor != 0)
        {
            // Repack only this disposable test database, including the control. Keep setup outside the timer.
            var alter = fillFactor switch
            {
                50 => """ALTER TABLE "RankedScores" SET (fillfactor = 50)""",
                75 => """ALTER TABLE "RankedScores" SET (fillfactor = 75)""",
                100 => """ALTER TABLE "RankedScores" SET (fillfactor = 100)""",
                _ => throw new ArgumentException("Expected a ranked score fillfactor of 50, 75 or 100.")
            };

            await database.Context.Database.ExecuteSqlRawAsync(alter);
            await database.Context.Database.ExecuteSqlRawAsync("""VACUUM (FULL, ANALYZE) "RankedScores" """);
        }

        using var http = await workload.ClientAsync();
        var commands = new ConcurrentImportQueries();
        await using var provider = Services(database, commands, http, deferHistoryRanks: mode != "inline");
        using var worker = ActivatorUtilities.CreateInstance<PendingMapRankWorker>(provider);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));

        if (mode == "deferred") await worker.StartAsync(timeout.Token);
        Console.WriteLine(
            $"Rank mode {mode}, populated {populated}, workers {workers}, fillfactor override {fillFactor}");
        try
        {
            await workload.MeasureAsync(provider, commands, workers, mode == "inline" ? null : FinishRanksAsync,
                timeout.Token);
        }
        finally
        {
            if (mode == "deferred") await worker.StopAsync(CancellationToken.None);
        }

        (await database.Context.PendingMapRanks.AnyAsync(timeout.Token)).Should().BeFalse();
        await workload.VerifyAsync(database.Context);

        async Task FinishRanksAsync()
        {
            if (mode == "batch")
            {
                await using var db = database.CreateContext(commands);

                await PendingMapRankPipeline.DrainAsync(db, timeout.Token);
                return;
            }

            while (await database.Context.PendingMapRanks.AnyAsync(timeout.Token))
                await Task.Delay(20, timeout.Token);
        }

        static int Setting(string name, int fallback)
            => Environment.GetEnvironmentVariable($"GUILDSABER_CONCURRENT_{name}") is { } value
                ? int.Parse(value)
                : fallback;
    }

    private sealed class ConcurrentImportQueries : DbCommandInterceptor
    {
        public int Count;
        public int RankUpdates;
        public long RankWrites;

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DENSE_RANK()", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref RankUpdates);
                Interlocked.Add(ref RankWrites, result);
            }

            return ValueTask.FromResult(result);
        }

        public override DbCommand CommandInitialized(CommandEndEventData eventData, DbCommand result)
        {
            Interlocked.Increment(ref Count);

            return result;
        }
    }

    private sealed record ConcurrentHistories(int Players, int Plays, int Groups, bool Populated)
    {
        // Keep provider IDs separate from the five-million-play seed while reusing the same local indices.
        private const int FirstScoreId = 20_000_001;
        private int ExistingPlayers => Populated ? ScaleMembers : 0;
        private int Passes => Plays / 5;
        private int Maps => checked(Passes * Groups);
        private int CatalogSize => Populated ? ScaleMaps : Maps;
        private int PoolSize => (CatalogSize + BenchmarkLevels - 1) / BenchmarkLevels;

        public async Task SeedAsync(PointCurveTestDatabase database)
        {
            var db = database.Context;

            if (Populated)
            {
                if (Maps > ScaleMaps || Plays - Passes > ScaleMaps)
                    throw new ArgumentException("The existing dataset has 10,000 ranked and 10,000 unranked maps.");

                await SeedScaleAsync(database);
            }
            else
            {
                await PointCurveTestDatabase.AddMapsAsync(db, Maps, Plays - Passes);
                await ConfigureBenchmarkAsync(db, PoolSize);
            }

            for (var player = 1; player <= Players; player++)
            {
                var id = ExistingPlayers + player;
                var linked = IngestionAccount(id);

                if (id > 1) await database.AddPlayerAsync(id);
                await db.Players
                    .Where(x => x.Id == new PlayerId(id))
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked));
            }
        }

        // Every fifth play is ranked. Each group shares maps but rotates the first one so that
        // players don't all need the same map locks in their first 128-play batch.
        private int Difficulty(int player, int play)
        {
            if (play % 5 != 0) return CatalogSize + play - play / 5;

            var group = (player - 1) % Groups;
            var offset = (player - 1) / Groups * 31;
            var ordinal = group + Groups * ((play / 5 + offset) % Passes);

            // Spread a small shared set across the same sixteen achievement pools as a full catalog.
            return Maps == CatalogSize ? 1 + ordinal : 1 + ordinal * (CatalogSize - 1) / Math.Max(1, Maps - 1);
        }

        private static int Score(int player, int play) => 650 + (17 * player + 7 * play) % 251;

        public async Task<HttpClient> ClientAsync()
        {
            var pages = Enumerable.Range(1, Players).ToDictionary(
                player => $"/player/{IngestionAccount(ExistingPlayers + player)}/scores",
                player => Enumerable.Range(0, Plays)
                    .Select(play =>
                    {
                        var leaderboard = BLLeaderboardId.TryCreate($"map{Difficulty(player, play)}").Value;
                        var id = FirstScoreId + (player - 1) * Plays + play;
                        var score = Score(player, play);

                        return PlayerScore(IngestionAccount(ExistingPlayers + player), leaderboard,
                                _ingestionTime.AddSeconds(play),
                                id, score, 1) with
                            {
                                Accuracy = score / 1000f
                            };
                    })
                    .Chunk(100)
                    .Select((data, page) => JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        metadata = new { itemsPerPage = 100, page = page + 1, total = Plays }, data
                    }, JsonSerializerOptions.Web))
                    .ToArray());

            using var template = ScoreStatisticsResponse();
            var stats = JsonNode.Parse(await template.Content.ReadAsStringAsync())!;
            var statistics = new Dictionary<int, byte[]>();

            for (var score = 650; score <= 900; score++)
            {
                var accuracy = score / 1000d;

                stats["winTracker"]!["totalScore"] = score;
                stats["scoreGraphTracker"]!["graph"] = JsonSerializer.SerializeToNode(
                    Enumerable.Range(0, 128).Select(i => accuracy - (127 - i) / 10_000d));
                statistics[score] = JsonSerializer.SerializeToUtf8Bytes(stats);
            }

            return new HttpClient(new ScoreHandler((uri, _) => Task.FromResult(Respond(uri))))
            {
                BaseAddress = new Uri("https://beatleader.test/")
            };

            HttpResponseMessage Respond(Uri uri)
            {
                if (uri.Host == "cdn.scorestats.beatleader.com")
                {
                    var index = int.Parse(Path.GetFileNameWithoutExtension(uri.AbsolutePath)) - FirstScoreId;
                    var score = Score(index / Plays + 1, index % Plays);

                    return new HttpResponseMessage(HttpStatusCode.OK)
                        { Content = new ByteArrayContent(statistics[score]) };
                }

                var page = int.Parse(HttpUtility.ParseQueryString(uri.Query)["page"]!);
                var history = pages[uri.AbsolutePath];

                return page > history.Length
                    ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(history[page - 1]) };
            }
        }

        public async Task MeasureAsync(ServiceProvider provider, ConcurrentImportQueries commands, int workers,
            Func<Task>? finishRanks, CancellationToken token)
        {
            using var slots = new SemaphoreSlim(workers);
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var timer = new Stopwatch();
            var tasks = Enumerable.Range(1, Players).Select(ImportAsync).ToArray();

            timer.Start();
            start.SetResult();
            var completed = await Task.WhenAll(tasks);
            var imported = timer.Elapsed.TotalMilliseconds;

            if (finishRanks is not null) await finishRanks();
            timer.Stop();
            Array.Sort(completed);
            var median = (completed[(Players - 1) / 2] + completed[Players / 2]) / 2;

            Console.WriteLine($"Concurrent imports {Players} × {Plays}, {ExistingPlayers} existing members, "
                              + $"{Groups} groups, {Maps} ranked maps: "
                              + $"imports {imported:F1} ms, total {timer.Elapsed.TotalMilliseconds:F1} ms, "
                              + $"p50 {median:F1} ms, p95 {completed[(int)Math.Ceiling(Players * 0.95) - 1]:F1} ms, "
                              + $"{commands.Count} commands, {commands.RankUpdates} rank statements, {commands.RankWrites} rank writes");

            async Task<double> ImportAsync(int player)
            {
                await start.Task;
                await slots.WaitAsync(token);
                try
                {
                    await using var scope = provider.CreateAsyncScope();
                    var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();
                    var id = ExistingPlayers + player;

                    await pipeline.ImportBeatLeaderScoresAsync(new PlayerId(id), IngestionAccount(id), token);
                    return timer.Elapsed.TotalMilliseconds;
                }
                finally
                {
                    slots.Release();
                }
            }
        }

        public async Task VerifyAsync(ServerDbContext db)
        {
            var first = new PlayerId(ExistingPlayers + 1);
            var ranked = (Populated ? 2_000_000 : 0) + Players * Passes * 2;

            (await db.Scores.CountAsync()).Should().Be((Populated ? 5_000_000 : 0) + Players * Plays);
            var counts = await db.BeatLeaderScores
                .Where(x => x.PlayerId >= first && x.Statistics != null && x.StatisticsRetry == null)
                .GroupBy(x => x.PlayerId)
                .Select(x => new { Player = x.Key, Total = x.Count() })
                .ToDictionaryAsync(x => x.Player, x => x.Total);

            counts.Should().HaveCount(Players);
            counts.Values.Should().OnlyContain(x => x == Plays);
            (await db.RankedScores.CountAsync()).Should().Be(ranked);
            var correct = await db.Database.SqlQueryRaw<int>("""
                                                             SELECT count(*)::integer AS "Value" FROM (
                                                                 SELECT "Rank", dense_rank() OVER (
                                                                     PARTITION BY "RankedMapId", "PointId" ORDER BY "RawPoints" DESC, "EffectiveScore" DESC
                                                                 ) AS expected
                                                                 FROM "RankedScores" WHERE "IsSelected" AND "Type" = 0
                                                             ) ranks WHERE "Rank" = expected
                                                             """).SingleAsync();

            correct.Should().Be(ranked);
            var members = await db.ContextMembers.Where(x => x.PlayerId >= first).ToArrayAsync();
            var totals = (await db.MemberPointStats.Where(x => x.PlayerId >= first && x.CategoryId == null)
                    .ToArrayAsync())
                .ToLookup(x => x.PlayerId);
            var progress = (await db.MemberAchievementStats.Where(x => x.PlayerId >= first).ToArrayAsync())
                .ToLookup(x => x.PlayerId);
            var balances = (await db.MemberCategoryXp.Where(x => x.PlayerId >= first).ToArrayAsync())
                .ToLookup(x => x.PlayerId);

            var plays = Enumerable.Range(0, Passes).Select(i => 5 * i).ToArray();

            members.Should().HaveCount(Players);
            foreach (var member in members)
            {
                var id = member.PlayerId;
                var player = id.Value - ExistingPlayers;
                var points = plays.Select(play => 100 + Score(player, play) / 40d).OrderDescending().ToArray();
                var pools = plays.GroupBy(play => (Difficulty(player, play) - 1) / PoolSize + 1)
                    .Where(group => group.Count() >= MapsPerLevel)
                    .Select(group => group.Key)
                    .ToArray();
                var xp = 2.5f * Passes + 5 * pools.Length;
                var earned = pools.Length + pools.Count(level => 25 * level <= xp);

                member.Xp.Should().Be(Xp.TryCreate(xp).Value);
                progress[id].Sum(x => x.PassCount).Should().Be(Passes);
                progress[id].Count(x => x.IsEarned).Should().Be(earned);
                balances[id].Sum(x => x.Xp).Should().Be(2.5f * Passes);
                totals[id].Should().HaveCount(2);
                foreach (var total in totals[id])
                {
                    var expected = total.PointId == _point
                        ? points.Sum()
                        : points.Select((value, i) => value * Math.Pow(WeightingSettings.Default.Multiplier, i)).Sum();

                    total.PassCount.Should().Be(Passes);
                    total.Points.Should().BeApproximately((float)expected, 0.01f);
                }
            }
        }
    }
}