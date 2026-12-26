using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Guilds.Points;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public class ContextStatTests
{
    [Test]
    public async Task PassRanks_ShouldCompareTheSamePointAndCategoryForEveryPlayer()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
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

        var empty = await ContextStatEndpoints.GetMemberContextStatsAsync(contextId, playerId, db, default);

        empty.Result.Should().BeOfType<Ok<MemberContextStat>>().Which.Value.PassCountsWithRank.Should().BeEmpty();

        db.MemberPointStats.AddRange(
            Stat(1, other, null, 50), Stat(1, other, category.Id, 35),
            Stat(1, point, null, 10), Stat(1, point, category.Id, 1),
            Stat(2, point, null, 5), Stat(2, point, category.Id, 2),
            Stat(3, point, null, 10), Stat(3, point, category.Id, 1));
        await db.SaveChangesAsync();

        var result = await ContextStatEndpoints.GetMemberContextStatsAsync(contextId, playerId, db, default);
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