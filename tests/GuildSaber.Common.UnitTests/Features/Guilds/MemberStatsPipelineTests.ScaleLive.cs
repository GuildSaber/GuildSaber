using System.Diagnostics;
using AwesomeAssertions;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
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
    // Use the member imported before both full-map operations. The 20 ranked plays are below
    // the existing third-place benchmark, so the stream does not regenerate any more curves.
    private static async Task MeasureScaleLiveMixAsync(PointCurveTestDatabase database)
    {
        var db = database.Context;
        var player = new PlayerId(ScaleMembers + 1);
        var platform = IngestionAccount(player.Value).PlatformAccountId;
        var stored = db.BeatLeaderScores.Where(x => x.PlayerId == player);
        var statistics = (await stored.OrderBy(x => x.Id).FirstAsync()).Statistics
                         ?? throw new InvalidOperationException("Expected history statistics for player 5001.");
        var start = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var plays = Enumerable.Range(0, 100).Select(i => new BeatLeaderScore
        {
            PlayerId = player, BeatLeaderScoreId = BeatLeaderScoreId.TryCreate(20_000_001 + i).Value,
            SongDifficultyId = new SongDifficultyId(i % 5 == 0
                ? 1_110 + 50 * (i / 5)
                : 12_001 + i),
            SetAt = start.AddMinutes(i), Statistics = statistics,
            BaseScore = BaseScore.TryCreate(700).Value, Modifiers = default, BadCuts = 0, MissedNotes = 0,
            IsFullCombo = false, MaxCombo = 1
        }).ToArray();
        var ids = plays.Select(x => x.SongDifficultyId).ToArray();

        (await stored.AnyAsync(x => ((IEnumerable<SongDifficultyId>)ids).Contains(x.SongDifficultyId)))
            .Should().BeFalse("the run must target fresh difficulties");
        var before = await stored.CountAsync();
        var totals = db.MemberPointStats.Where(x => x.PlayerId == player);
        var passes = await totals.Where(x => x.CategoryId == null).ToDictionaryAsync(x => x.PointId, x => x.PassCount);

        passes.Should().HaveCount(2);
        var progress = db.MemberAchievementStats.Where(x => x.PlayerId == player);
        var xp = await db.ContextMembers.Where(x => x.PlayerId == player).Select(x => x.Xp).SingleAsync();
        var commands = new CommandCounter();
        await using var provider = Services(database, commands);
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var elapsed = new double[plays.Length];
        var timer = Stopwatch.StartNew();

        for (var i = 0; i < plays.Length; i++)
        {
            var play = plays[i];
            var timestamp = Stopwatch.GetTimestamp();

            await scores.ImportLiveAsync(play, platform, CancellationToken.None);

            elapsed[i] = Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
        }

        timer.Stop();
        var expectedPasses = passes[_point] + 20;
        var after = await stored.CountAsync();

        after.Should().Be(before + 100);
        (await stored.CountAsync(x => ((IEnumerable<SongDifficultyId>)ids).Contains(x.SongDifficultyId)))
            .Should().Be(100);
        var stats = await totals.ToArrayAsync();

        stats.Should().HaveCount(10);
        foreach (var (point, previous) in passes)
        {
            var selected = await db.PointGivingRankedScores
                .Where(x => x.PlayerId == player && x.PointId == point && x.IsSelected)
                .ToArrayAsync();

            selected.Should().HaveCount(previous + 20).And.OnlyContain(x => x.Rank > 0);
            selected.Count(x => ids.Contains(x.SongDifficultyId)).Should().Be(20);
            var stat = stats.Single(x => x.PointId == point && x.CategoryId == null);

            stat.PassCount.Should().Be(previous + 20);
            stats.Where(x => x.PointId == point && x.CategoryId != null).Sum(x => x.PassCount)
                .Should().Be(previous + 20);
            var expected = selected.OrderByDescending(x => (float)x.RawPoints)
                .Select((x, i) => (float)x.RawPoints * (point == _point ? 1d : Math.Pow(0.95d, i))).Sum();

            stat.Points.Should().BeApproximately((float)expected, 0.1f);
        }

        var earned = await progress.ToArrayAsync();

        earned.Should().HaveCount(32).And.OnlyContain(x => x.IsEarned);
        earned.Sum(x => x.PassCount).Should().Be(expectedPasses);
        var newXp = (await db.ContextMembers.SingleAsync(x => x.PlayerId == player)).Xp;

        newXp.Should().Be(Xp.TryCreate(2.5f * expectedPasses + 5 * 16).Value);
        (newXp.Value - xp!.Value).Should().Be(50);
        var categories = await db.MemberCategoryXp.Where(x => x.PlayerId == player).ToArrayAsync();

        categories.Should().HaveCount(4);
        categories.Sum(x => x.Xp).Should().Be(2.5f * expectedPasses);

        Console.WriteLine($"Mixed live total {timer.Elapsed.TotalMilliseconds:F2} ms, "
                          + $"ranked {elapsed.Where((_, i) => i % 5 == 0).Sum():F2} ms, "
                          + $"unranked {elapsed.Where((_, i) => i % 5 != 0).Sum():F2} ms, "
                          + $"last90 {elapsed.Skip(10).Sum():F2} ms, {commands.Count} commands, "
                          + $"{after} plays, {expectedPasses} passes per point, {newXp} XP, {earned.Length} earned");
    }
}