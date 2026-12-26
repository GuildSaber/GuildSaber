using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.ContextStats;
using GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Guilds.Points;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public class ContextStatTests
{
    private sealed class PauseFirstRead : DbCommandInterceptor
    {
        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Reads { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (++Reads == 1)
            {
                Paused.SetResult();
                await Resume.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    [Test]
    public async Task OverlappingReads_ShouldShareAFreshQueryAndRankAgainstPlayersOutsideTheBatch()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var contextId = new ContextId(2);
        var pointId = new PointId(3);
        var playerId = new PlayerId(1);
        var pause = new PauseFirstRead();
        var category = new Category
        {
            GuildId = new GuildId(2), ContextId = contextId, Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };
        await using var services = new ServiceCollection()
            .AddScoped(_ => database.CreateContext(pause))
            .AddSingleton<ContextStatRanks>()
            .BuildServiceProvider();
        var ranks = services.GetRequiredService<ContextStatRanks>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = timeout.Token;

        await database.AddPlayerAsync(2);
        await database.AddPlayerAsync(3);
        db.Categories.Add(category);
        await db.SaveChangesAsync(token);
        db.MemberPointStats.AddRange(
            Stat(1, 200, 10), Stat(2, 50, 2), Stat(3, 100, 10),
            Stat(1, 20, 1, category.Id), Stat(2, 20, 3, category.Id), Stat(3, 10, 2, category.Id));
        await db.SaveChangesAsync(token);

        var first = ranks.GetAsync(contextId, playerId, token);
        Task<ContextStatRanks.RankedStat[]> updated;
        Task<ContextStatRanks.RankedStat[]> other;

        try
        {
            await pause.Paused.Task.WaitAsync(token);
            await db.MemberPointStats
                .Where(x => x.PlayerId == playerId && x.CategoryId == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Points, 100f), token);

            updated = ranks.GetAsync(contextId, playerId, token);
            other = ranks.GetAsync(contextId, new PlayerId(2), token);
            using var cancelled = new CancellationTokenSource();
            var abandoned = ranks.GetAsync(contextId, playerId, cancelled.Token);

            cancelled.Cancel();
            abandoned.IsCanceled.Should().BeTrue();
        }
        finally
        {
            pause.Resume.TrySetResult();
        }

        (await first).First().Points.Should().Be(200);
        (await updated).Should().Equal(
            new ContextStatRanks.RankedStat(playerId, pointId, null, 100, "CAP", 10, 1, 1),
            new ContextStatRanks.RankedStat(playerId, pointId, category.Id, 20, "CAP", 1, 1, 3));
        (await other).Should().Equal(
            new ContextStatRanks.RankedStat(new PlayerId(2), pointId, null, 50, "CAP", 2, 3, 3),
            new ContextStatRanks.RankedStat(new PlayerId(2), pointId, category.Id, 20, "CAP", 3, 1, 1));
        pause.Reads.Should().Be(2);

        MemberPointStat Stat(int player, float points, int passes, CategoryId? categoryId = null) => new()
        {
            GuildId = new GuildId(2),
            ContextId = contextId,
            PlayerId = new PlayerId(player),
            PointId = pointId,
            CategoryId = categoryId,
            Points = points,
            PassCount = passes
        };
    }

    [Test]
    public async Task PassRanks_ShouldCompareTheSamePointAndCategoryForEveryPlayer()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var services = new ServiceCollection()
            .AddScoped(_ => database.CreateContext())
            .AddSingleton<ContextStatRanks>()
            .BuildServiceProvider();
        var ranks = services.GetRequiredService<ContextStatRanks>();
        var db = database.Context;
        var guildId = new GuildId(2);
        var contextId = new ContextId(2);
        var playerId = new PlayerId(1);

        await database.AddPlayerAsync(2);
        await database.AddPlayerAsync(3);

        var context = await db.Contexts
            .AsTracking()
            .Include(x => x.Points)
            .SingleAsync();
        var point = context.Points.Single();
        var other = new Point
        {
            GuildId = guildId,
            Info = PointInfo.TryCreate("CPP", "Second point").Value,
            CurveSettings = point.CurveSettings
        };
        var category = new Category
        {
            GuildId = guildId, ContextId = contextId, Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };

        context.Points.Add(other);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var empty = await ContextStatEndpoints.GetMemberContextStatsAsync(contextId, playerId, db, ranks, default);

        empty.Result.Should().BeOfType<Ok<MemberContextStat>>().Which.Value.PassCountsWithRank.Should().BeEmpty();

        db.MemberPointStats.AddRange(
            Stat(1, other, null, 50), Stat(1, other, category.Id, 35),
            Stat(1, point, null, 10), Stat(1, point, category.Id, 1),
            Stat(2, point, null, 5), Stat(2, point, category.Id, 2),
            Stat(3, point, null, 10), Stat(3, point, category.Id, 1));
        await db.SaveChangesAsync();

        var result = await ContextStatEndpoints.GetMemberContextStatsAsync(contextId, playerId, db, ranks, default);
        var stats = result.Result.Should().BeOfType<Ok<MemberContextStat>>().Which.Value;

        stats.PassCountsWithRank.Should().Equal(new PassCountWithRank(null, 10, 1),
            new PassCountWithRank(category.Id, 1, 2));
        stats.SimplePointsWithRank.Should().HaveCount(4);

        MemberPointStat Stat(int player, Point unit, CategoryId? categoryId, int passes) => new()
        {
            GuildId = guildId,
            ContextId = contextId,
            PlayerId = new PlayerId(player),
            PointId = unit.Id,
            CategoryId = categoryId,
            PassCount = passes
        };
    }
}