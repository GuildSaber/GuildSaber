using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Achievements.Lines;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using LinqKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;

namespace GuildSaber.Common.UnitTests.Features.Achievements;

public class AchievementWriteTests
{
    private sealed class CommitFailure(bool afterCommit) : DbTransactionInterceptor
    {
        public bool FailNextCommit { get; set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (!afterCommit) FailOnce();
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (afterCommit) FailOnce();
            return Task.CompletedTask;
        }

        private void FailOnce()
        {
            if (!FailNextCommit) return;
            FailNextCommit = false;
            throw new TimeoutException("Simulated timeout while committing an achievement write.");
        }
    }

    private sealed class RefreshQueue : IBackgroundTaskQueue
    {
        public int Count { get; private set; }

        public ValueTask QueueBackgroundWorkItemAsync(Func<CancellationToken, ValueTask> workItem)
        {
            Count++;
            return ValueTask.CompletedTask;
        }

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AchievementWrites_ShouldRecoverFromAnUncertainCommit(bool afterCommit)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var fault = new CommitFailure(afterCommit);
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql(database.Context.Database.GetConnectionString(), npgsql =>
                npgsql.EnableRetryOnFailure(2, TimeSpan.Zero, null))
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        options.WithExpressionExpanding().AddInterceptors(fault);
        await using var db = new ServerDbContext(options.Options);
        await using var services = new ServiceCollection().BuildServiceProvider();
        var queue = new RefreshQueue();
        var service = new AchievementService(db, queue, services.GetRequiredService<IServiceScopeFactory>());
        var contextId = await db.Contexts.Select(x => x.Id).SingleAsync();

        fault.FailNextCommit = true;
        var created = await service.CreateAsync(contextId, XpLevel("One level"), CancellationToken.None);
        (await db.Achievements.SingleAsync()).Id.Should().Be(created.Value.Id);
        queue.Count.Should().Be(1);

        fault.FailNextCommit = true;
        var deleted = await service.DeleteAsync(contextId, created.Value.Id,
            CancellationToken.None);
        deleted.Should().BeOfType<AchievementService.DeletionResult.Deleted>();
        (await db.Achievements.AnyAsync()).Should().BeFalse();
        queue.Count.Should().Be(2);

        var missing = await service.CreateAsync(new ContextId(int.MaxValue), XpLevel("No context"),
            CancellationToken.None);
        missing.Error.Should().BeOfType<AchievementService.SaveError.NotFound>();
        queue.Count.Should().Be(2);
    }

    [Test]
    public async Task AchievementEdit_ShouldPreserveUnchangedPrerequisiteGroupIds()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var queue = new RefreshQueue();
        var service = new AchievementService(db, queue, services.GetRequiredService<IServiceScopeFactory>());
        var token = CancellationToken.None;
        var contextId = await db.Contexts.Select(x => x.Id).SingleAsync(token);
        var first = (await service.CreateAsync(contextId, XpLevel("First"), token)).Value.Id;
        var second = (await service.CreateAsync(contextId, XpLevel("Second"), token)).Value.Id;
        var third = (await service.CreateAsync(contextId, XpLevel("Third"), token)).Value.Id;
        var unchanged = new PrerequisiteGroup(2, [first, second]);
        var request = new SaveAchievement(new AchievementInfo("Milestone", 0), new Requirement.Milestone(),
            PrerequisiteGroups: [unchanged, new PrerequisiteGroup(1, [third])]);
        var created = (await service.CreateAsync(contextId, request, token)).Value;
        var initialRefreshes = queue.Count;

        var reordered = (await service.UpdateAsync(contextId, created.Id, request with
        {
            PrerequisiteGroups =
            [new PrerequisiteGroup(1, [third]), unchanged with { AchievementIds = [second, first] }]
        }, token)).Value;
        reordered.PrerequisiteGroups.Should().BeEquivalentTo(created.PrerequisiteGroups);
        queue.Count.Should().Be(initialRefreshes);

        var updated = (await service.UpdateAsync(contextId, created.Id, request with
        {
            PrerequisiteGroups = [unchanged, new PrerequisiteGroup(1, [first])]
        }, token)).Value;
        updated.PrerequisiteGroups[0].Should().BeEquivalentTo(created.PrerequisiteGroups[0]);
        updated.PrerequisiteGroups[1].Id.Should().NotBe(created.PrerequisiteGroups[1].Id);
        queue.Count.Should().Be(initialRefreshes + 1);
    }

    [Test]
    public async Task LineReorder_ShouldPreserveAchievementPrerequisitesAndSparseProgress()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var service =
            new AchievementService(db, new RefreshQueue(), services.GetRequiredService<IServiceScopeFactory>());
        var context = await db.Contexts.SingleAsync();
        var playerId = new PlayerId(1);
        var first = (await service.CreateAsync(context.Id, XpLevel("First"), CancellationToken.None)).Value.Id;
        var next = (await service.CreateAsync(context.Id, new SaveAchievement(new AchievementInfo("Next", 0),
            new Requirement.XpThreshold(Xp.TryCreate(10).Value),
            PrerequisiteGroups: [new PrerequisiteGroup(1, [first])]), CancellationToken.None)).Value.Id;
        var lines = new AchievementLineService(db, service);
        var line = (await lines.SaveAsync(context.Id, null,
            new AchievementLineRequests.Definition("Main", [first, next]), CancellationToken.None)).Value;
        (await lines.SaveAsync(context.Id, line.Id,
                new AchievementLineRequests.Definition("Main", [next, first]), CancellationToken.None))
            .Value.AchievementIds.Should().Equal(next, first);

        await new MemberAchievementStatsPipeline(db, NullLogger<MemberAchievementStatsPipeline>.Instance)
            .ExecuteAsync(playerId, context.GuildId, context.Id);
        var stats = await db.MemberAchievementStats.SingleAsync();
        stats.AchievementId.Should().Be(first);
        stats.IsEarned.Should().BeTrue();
        (await db.AchievementPrerequisites.SingleAsync()).RequiredAchievementId.Should().Be(first);
    }

    private static SaveAchievement XpLevel(string name)
        => new(new AchievementInfo(name, 0), new Requirement.XpThreshold(default));

    [Test]
    public async Task ProfileEdits_ShouldPreserveIndependentItemsAndRejectCompetingMainLines()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var second = database.CreateContext();
        await using var third = database.CreateContext();
        await using var services = new ServiceCollection().BuildServiceProvider();

        AchievementProfileService Editor(ServerDbContext db) => new(db,
            new AchievementService(db, new RefreshQueue(), services.GetRequiredService<IServiceScopeFactory>()));

        var db = database.Context;
        var contextId = await db.Contexts.Select(x => x.Id).SingleAsync();
        var firstLine = new AchievementLine { ContextId = contextId, Name = "Main" };
        var secondLine = new AchievementLine { ContextId = contextId, Name = "Tech" };
        var thirdLine = new AchievementLine { ContextId = contextId, Name = "Jumps" };
        db.AddRange(firstLine, secondLine, thirdLine);
        await db.SaveChangesAsync();
        var editor = Editor(db);
        var token = CancellationToken.None;
        (await editor.SaveDefaultsAsync(contextId, new AchievementProfileRequests.Defaults([], firstLine.Id), token))
            .IsSuccess.Should().BeTrue();
        var items = new AchievementProfileRequests.Selection([
            new AchievementProfileRequests.Item.Line(thirdLine.Id),
            new AchievementProfileRequests.Item.Line(firstLine.Id)
        ]);

        var chooseSecond = editor.ChangeMainLineAsync(contextId,
            new AchievementProfileRequests.ChangeMainLine(secondLine.Id, firstLine.Id), token);
        var chooseThird = Editor(second).ChangeMainLineAsync(contextId,
            new AchievementProfileRequests.ChangeMainLine(thirdLine.Id, firstLine.Id), token);
        var reorder = Editor(third).SaveDefaultItemsAsync(contextId, items, token);
        await Task.WhenAll(chooseSecond, chooseThird, reorder);

        (await reorder).IsSuccess.Should().BeTrue();
        var selections = new[] { await chooseSecond, await chooseThird };
        var winner = selections.Single(x => x.IsSuccess).Value.MainLineId;
        selections.Single(x => x.IsFailure).Error.Should().BeOfType<AchievementProfileService.MainLineError.Changed>();
        (await editor.ChangeMainLineAsync(contextId,
            new AchievementProfileRequests.ChangeMainLine(winner, firstLine.Id), token)).IsSuccess.Should().BeTrue();
        (await editor.ChangeMainLineAsync(contextId, new AchievementProfileRequests.ChangeMainLine(null, firstLine.Id),
                token)).Error
            .Should().BeOfType<AchievementProfileService.MainLineError.Changed>();
        var profile = await editor.ReadDefaultsAsync(contextId, token);
        profile!.MainLineId.Should().Be(winner);
        profile.Items.Should().Equal(items.Items);

        (await editor.ChangeMainLineAsync(contextId, new AchievementProfileRequests.ChangeMainLine(null, winner),
            token)).Value.MainLineId.Should().BeNull();
        (await editor.ChangeMainLineAsync(contextId, new AchievementProfileRequests.ChangeMainLine(null, winner),
            token)).IsSuccess.Should().BeTrue();
        (await editor.ChangeMainLineAsync(contextId,
                new AchievementProfileRequests.ChangeMainLine(new AchievementLineId(int.MaxValue), null), token)).Error
            .Should().BeOfType<AchievementProfileService.MainLineError.NotFound>();
        (await editor.ReadDefaultsAsync(contextId, token))!.Items.Should().Equal(items.Items);
    }
}