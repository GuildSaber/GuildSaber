using System.Drawing;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GuildSaber.Common.UnitTests.Features.Achievements;

public class AchievementDatabaseTests
{
    [Test]
    public async Task ReferencedRows_ShouldBlockDeletionAndAllowContextCascade()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var contextId = new ContextId(2);
        var category = new Category
        {
            ContextId = contextId, GuildId = new GuildId(2), Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var threshold = new XpThresholdAchievement(default, contextId, new AchievementInfo("Threshold", Color.White),
            default, default, Xp.TryCreate(100).Value) { RequiredXpCategoryId = category.Id };
        var line = new AchievementLine { ContextId = contextId, Name = "Main" };
        db.AddRange(threshold, line);
        await db.SaveChangesAsync();
        db.AchievementLineCheckpoints.Add(new AchievementLineCheckpoint
        {
            ContextId = contextId, LineId = line.Id, AchievementId = threshold.Id, Position = 0
        });
        await db.SaveChangesAsync();

        var categoryError = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Categories.Where(x => x.Id == category.Id).ExecuteDeleteAsync());
        (categoryError?.SqlState).Should().Be(PostgresErrorCodes.ForeignKeyViolation);
        var checkpointError = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Achievements.Where(x => x.Id == threshold.Id).ExecuteDeleteAsync());
        (checkpointError?.SqlState).Should().Be(PostgresErrorCodes.ForeignKeyViolation);

        (await db.Contexts.Where(x => x.Id == contextId).ExecuteDeleteAsync()).Should().Be(1);
        (await db.AchievementLineCheckpoints.AnyAsync(x => x.ContextId == contextId)).Should().BeFalse();
    }

    [Test]
    public async Task MainLineAndCheckpointPositions_ShouldChangeInOneSave()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var contextId = new ContextId(2);
        var nextLine = new AchievementLine { ContextId = contextId, Name = "Next main" };
        var previousLine = new AchievementLine { ContextId = contextId, Name = "Previous main" };
        var firstAchievement = new MilestoneAchievement(default, contextId,
            new AchievementInfo("First checkpoint", Color.White), default, default);
        var secondAchievement = new MilestoneAchievement(default, contextId,
            new AchievementInfo("Second checkpoint", Color.White), default, default);
        db.AddRange(nextLine, previousLine, firstAchievement, secondAchievement);
        await db.SaveChangesAsync();

        var selection = new ContextMainAchievementLine { ContextId = contextId, LineId = previousLine.Id };
        var first = new AchievementLineCheckpoint
        {
            ContextId = contextId, LineId = nextLine.Id, AchievementId = firstAchievement.Id, Position = 0
        };
        var second = new AchievementLineCheckpoint
        {
            ContextId = contextId, LineId = nextLine.Id, AchievementId = secondAchievement.Id, Position = 1
        };
        db.AddRange(selection, first, second);
        await db.SaveChangesAsync();

        selection.LineId = nextLine.Id;
        (first.Position, second.Position) = (second.Position, first.Position);
        await db.SaveChangesAsync();

        (await db.ContextMainAchievementLines.SingleAsync()).LineId.Should().Be(nextLine.Id);
        var order = await db.AchievementLineCheckpoints.OrderBy(x => x.Position).Select(x => x.AchievementId)
            .ToArrayAsync();
        order.Should().Equal(secondAchievement.Id, firstAchievement.Id);

        var duplicateError = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.AchievementLineCheckpoints.Where(x => x.LineId == nextLine.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Position, 0)));
        (duplicateError?.SqlState).Should().Be(PostgresErrorCodes.UniqueViolation);
    }

    [Test]
    public async Task SelectedPool_ShouldRejectLosingItsLastCategory()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var contextId = new ContextId(2);
        var category = new Category
        {
            ContextId = contextId, GuildId = new GuildId(2), Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };
        var pass = new RankedMapListAchievement(default, contextId, new AchievementInfo("Selected pool", Color.White),
            default, default, 1)
        {
            CategoryMatch = MapPoolCategoryMatch.AllSelected,
            PoolCategories = [category]
        };
        db.Achievements.Add(pass);
        await db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.Database.ExecuteSqlAsync(
                $"""DELETE FROM "AchievementPoolCategories" WHERE "ContextId" = {contextId.Value} AND "AchievementId" = {pass.Id.Value}"""));
        (error?.SqlState).Should().Be(PostgresErrorCodes.CheckViolation);
    }
}