using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Color = System.Drawing.Color;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task MemberBatch_ShouldKeepARestoredPassWhenTheLaterRefreshLeavesTotalsUnchanged(
        bool refreshAchievements, bool refreshPoints)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await database.AddPlayerAsync(2);
        await database.AddScoreAsync(1, 800, playerId: 2);

        var db = database.Context;
        var player = new PlayerId(2);
        var context = await db.Contexts.Include(x => x.Points).SingleAsync();
        var reward = Xp.TryCreate(10).Value;

        db.Achievements.Add(new DiffStarAchievement(default, context.Id, new AchievementInfo("One pass", Color.White),
            default, reward, default, 1));
        await db.SaveChangesAsync();

        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
        var members = scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>();
        await using var waiting = database.CreateContext(retry: true);
        var batch = new MemberStatsPipeline(waiting,
            new MemberPointStatsPipeline(waiting, NullLogger<MemberPointStatsPipeline>.Instance),
            new MemberAchievementStatsPipeline(waiting, NullLogger<MemberAchievementStatsPipeline>.Instance));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;

        await scores.RecalculatePlayerScoresForMapAsync(_map, _point, player, token: token);
        await members.RefreshAsync(player, context, token);
        (await db.RankedScores.ExecuteDeleteAsync(token)).Should().Be(1);

        // The batch sees no pass for player 2. Block it on player 1 without changing that row's version.
        await using var blocker = await db.Database.BeginTransactionAsync(token);

        await db.Database.ExecuteSqlRawAsync(
            """SELECT 1 FROM "ContextMembers" WHERE "PlayerId" = 1 FOR UPDATE""", token);
        var refresh = batch.ExecuteAsync(context, waiting.ContextMembers.Select(x => x.PlayerId), token: token);

        try
        {
            await PostgresTestServer.WaitForBlockedCommandAsync(db, refresh, token);
            refresh.IsCompleted.Should().BeFalse();

            // The restored pass gives exactly the points, achievement and XP already stored for player 2.
            await scores.RecalculatePlayerScoresForMapAsync(_map, _point, player, token: token);
            var candidates = db.ContextMembers.Where(x => x.PlayerId == player).Select(x => x.PlayerId);

            await members.ExecuteAsync(context, candidates, refreshAchievements, refreshPoints, token);
        }
        finally
        {
            await blocker.CommitAsync(CancellationToken.None);
            await refresh;
        }

        var total = await db.MemberPointStats.SingleAsync(x => x.PlayerId == player, token);
        var progress = await db.MemberAchievementStats.SingleAsync(x => x.PlayerId == player, token);

        total.PassCount.Should().Be(1);
        total.Points.Should().Be(120);
        progress.PassCount.Should().Be(1);
        progress.IsEarned.Should().BeTrue();
        (await db.ContextMembers.SingleAsync(x => x.PlayerId == player, token)).Xp.Should().Be(reward);
    }
}