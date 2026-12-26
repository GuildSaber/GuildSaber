using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Color = System.Drawing.Color;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    [Arguments(16)]
    [Arguments(129)]
    public async Task HistoryImport_ShouldRankPagesAndKeepRepeatedPlaysInOrder(int maps)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var linked = BeatLeaderId.TryParse("76561198126131670").Value;
        var player = new PlayerId(1);

        await PointCurveTestDatabase.AddMapsAsync(db, maps);
        await db.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LinkedAccounts.BeatLeaderId, linked));
        db.Achievements.Add(new DiffStarAchievement(default, new ContextId(2),
            new AchievementInfo("Pass XP", Color.White),
            default, default, DifficultyStar.TryCreate(10).Value, (uint)maps) { PerPassXp = Xp.TryCreate(5).Value });
        await db.SaveChangesAsync();

        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var data = Enumerable.Range(1, maps)
            .Select(i => PlayerScore(linked, BLLeaderboardId.TryCreate($"map{i}").Value, now.AddMinutes(i), i, 800, 1))
            .ToList();

        data.Add(data[0] with { MaxCombo = 5 });
        data.Add(PlayerScore(linked, data[0].LeaderboardId, now.AddHours(1), maps + 1, 900, 2));
        var page = 0;
        var pages = data.Chunk(100).ToArray();
        using var http = new HttpClient(new ScoreHandler((uri, _) => Task.FromResult(
            uri.Host == "cdn.scorestats.beatleader.com" ? ScoreStatisticsResponse()
            : ++page > pages.Length ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    metadata = new { itemsPerPage = 100, page, total = data.Count }, data = pages[page - 1]
                })
            }))) { BaseAddress = new Uri("https://beatleader.test/") };
        var commands = new CommandCounter();
        await using var provider = Services(database, commands, http);
        await using var scope = provider.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>();

        await pipeline.ImportBeatLeaderScoresAsync(player, linked, default);

        (await db.Scores.CountAsync()).Should().Be(maps + 1);
        var firstId = data[0].Id;

        (await db.BeatLeaderScores.SingleAsync(x => x.BeatLeaderScoreId == firstId)).MaxCombo.Should().Be(5);
        var selected = await db.PointGivingRankedScores.Where(x => x.IsSelected).ToArrayAsync();

        selected.Should().HaveCount(maps).And.OnlyContain(x => x.Rank == 1);
        ((float)selected.Single(x => x.RankedMapId == _map).RawPoints).Should().Be(122.5f);
        (await db.MemberPointStats.SingleAsync()).PassCount.Should().Be(maps);
        (await db.MemberAchievementStats.SingleAsync()).IsEarned.Should().BeTrue();
        (await db.ContextMembers.SingleAsync()).Xp.Should().Be(Xp.TryCreate(maps * 5).Value);
        commands.Count.Should().BeLessThan(80, "each batch should share reads, locks and updates across maps");
    }
}
