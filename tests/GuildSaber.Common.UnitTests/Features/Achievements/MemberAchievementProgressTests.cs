using System.Data;
using System.Data.Common;
using System.Drawing;
using AwesomeAssertions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Members.AchievementStats;
using GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Common.UnitTests.Features.Achievements;

public class MemberAchievementProgressTests
{
    private static readonly ContextId _context = new(2);
    private static readonly GuildId _guild = new(2);
    private static readonly PlayerId _player = new(1);

    private sealed class PoolReads : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"RankedMaps\"", StringComparison.Ordinal)) Count++;

            return ValueTask.FromResult(result);
        }
    }

    [Test]
    public async Task HeadlineBar_ShouldUseAnEarlierVisibleEarnedThresholdInTheSameBalance()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var member = await db.ContextMembers.AsTracking().SingleAsync();
        member.Xp = Xp.CreateUnsafe(3150).Value;

        var category = new Category
        {
            GuildId = _guild, ContextId = _context, Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var first = Threshold("Level 24", 3000);
        var secret = Threshold("Secret checkpoint", 3100);
        secret.HideUntilEarned = true;
        var unearned = Threshold("Skipped checkpoint", 3125);
        var categoryThreshold = Threshold("Jump level", 500);
        categoryThreshold.RequiredXpCategoryId = category.Id;
        var milestone = new MilestoneAchievement(default, _context, new AchievementInfo("All-Rounder", Color.White),
            default, default);
        var next = Threshold("Level 25", 3250);

        var line = await AddMainLineAsync(db, first, secret, unearned, categoryThreshold, milestone, next);
        db.AddRange(Stat(first), Stat(secret), Stat(categoryThreshold), Stat(milestone));
        await db.SaveChangesAsync();

        await using var services = new ServiceCollection().AddSingleton<AchievementPoolCounts>().BuildServiceProvider();
        var progress = CreateService(db, services);
        var guest = (await progress.ReadAsync(_context, _player, null, default))!.MainLine!;
        var own = (await progress.ReadAsync(_context, _player, _player, default))!.MainLine!;

        guest.Id.Should().Be(line.Id);
        guest.Current.Should().BeOfType<CheckpointProgress.Visible>().Which.Achievement.Id.Should().Be(milestone.Id);
        guest.NextXpStart.Should().Be(Xp.CreateUnsafe(3000));
        own.NextXpStart.Should().Be(Xp.CreateUnsafe(3100));
        guest.Next.Should().BeOfType<CheckpointProgress.Visible>().Which.Requirement.Should()
            .Be(new RequirementProgress.XpThreshold(Xp.CreateUnsafe(3150).Value, Xp.CreateUnsafe(3250).Value, null));
    }

    [Test]
    public async Task LineInspection_ShouldReturnFullMapPoolCountsAndKeepHiddenSlots()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var visible = new DiffStarAchievement(default, _context, new AchievementInfo("Jumps", Color.White),
            default, default, DifficultyStar.CreateUnsafe(15), 1);
        var hidden = new MilestoneAchievement(default, _context, new AchievementInfo("Secret", Color.White),
            default, default) { HideUntilEarned = true };
        var line = await AddMainLineAsync(db, hidden, visible);
        var stat = Stat(visible);
        stat.PassCount = 1;
        db.Add(stat);
        await db.SaveChangesAsync();

        await using var services = new ServiceCollection().AddSingleton<AchievementPoolCounts>().BuildServiceProvider();
        var progress = CreateService(db, services);
        var detail = (await progress.ReadLineAsync(_context, _player, line.Id, null, default))!;

        detail.Checkpoints[0].Should().BeOfType<CheckpointProgress.Hidden>();
        detail.Checkpoints[1].Should().BeOfType<CheckpointProgress.Visible>().Which.Requirement.Should()
            .Be(new RequirementProgress.Pass(1, 1, 1));
        (await progress.ReadAchievementsAsync(_context, _player, hidden.Id, null, default)).Should().BeEmpty();
        var card = await progress.ReadAsync(_context, _player, null, default);
        card!.Trophies.Ruby.Should().Be(1);
    }

    [Test]
    public async Task PoolCounts_ShouldReuseTheReaderSnapshotWhileAnOverlappingMapEditCommits()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var pool = new DiffStarAchievement(default, _context, new AchievementInfo("Jumps", Color.White),
            default, default, DifficultyStar.CreateUnsafe(15), 1);
        db.Achievements.Add(pool);
        await db.SaveChangesAsync();

        var reads = new PoolReads();
        using var counts = new AchievementPoolCounts();
        await using var reader = database.CreateContext(reads);
        await using var writer = await db.Database.BeginTransactionAsync();
        var map = await db.RankedMaps.AsTracking().SingleAsync();
        map.Rating.DiffStar = DifficultyStar.CreateUnsafe(10);
        await db.SaveChangesAsync();

        await using var original = await reader.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var before = await reader.CurrentSnapshot().SingleAsync();
        var initial = await counts.ReadAsync(reader, _context, before, [pool.Id], default);
        await writer.CommitAsync();

        await using var later = database.CreateContext(reads);
        await using var current = await later.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var after = await later.CurrentSnapshot().SingleAsync();
        var updated = await counts.ReadAsync(later, _context, after, [pool.Id], default);
        var same = await reader.CurrentSnapshot().SingleAsync();
        var repeated = await counts.ReadAsync(reader, _context, same, [pool.Id], default);

        initial[pool.Id].Should().Be(1);
        updated[pool.Id].Should().Be(0);
        repeated[pool.Id].Should().Be(1);
        reads.Count.Should().Be(2);
    }

    [Test]
    public async Task Profile_ShouldCountEachPoolOnceAndApplyViewerVisibilityToTrophiesOutsideTheLine()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var checkpoint = new DiffStarAchievement(default, _context, new AchievementInfo("Jumps", Color.White),
            default, default, DifficultyStar.CreateUnsafe(15), 1);
        var hidden = new AccStarAchievement(default, _context, new AchievementInfo("Secret", Color.White),
            default, default, AccuracyStar.CreateUnsafe(5), 1) { HideUntilEarned = true };
        var unearned = new DiffStarAchievement(default, _context, new AchievementInfo("Locked", Color.White),
            default, default, DifficultyStar.CreateUnsafe(10), 2);
        db.Achievements.AddRange(hidden, unearned);
        await AddMainLineAsync(db, checkpoint);
        var earned = Stat(checkpoint);
        var secret = Stat(hidden);
        var locked = Stat(unearned);
        earned.PassCount = secret.PassCount = locked.PassCount = 1;
        locked.IsEarned = false;
        db.AddRange(earned, secret, locked);
        await db.SaveChangesAsync();

        var reads = new PoolReads();
        await using var reader = database.CreateContext(reads, retry: true);
        await using var services = new ServiceCollection().AddSingleton<AchievementPoolCounts>().BuildServiceProvider();
        var service = CreateService(reader, services);
        var own = (await service.ReadAsync(_context, _player, _player, default))!;

        reads.Count.Should().Be(1);
        own.Trophies.Ruby.Should().Be(2);
        own.MainLine!.Current.Should().BeOfType<CheckpointProgress.Visible>().Which.Requirement.Should()
            .Be(new RequirementProgress.Pass(1, 1, 1));
        (await service.ReadAsync(_context, _player, null, default))!.Trophies.Ruby.Should().Be(1);

        var map = await db.RankedMaps.AsTracking().SingleAsync();
        map.Rating.DiffStar = DifficultyStar.CreateUnsafe(10);
        await db.SaveChangesAsync();

        var updated = (await service.ReadAsync(_context, _player, null, default))!;
        updated.MainLine!.Current.Should().BeOfType<CheckpointProgress.Visible>().Which.Requirement.Should()
            .Be(new RequirementProgress.Pass(1, 1, 0));
        updated.Trophies.Ruby.Should().Be(0);
    }

    [Test]
    public async Task LineCatalog_ShouldOnlyIncludePublicCheckpointsWhenRequested()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var first = Threshold("First", 100);
        var hidden = Threshold("Secret", 200);
        hidden.HideUntilEarned = true;
        var last = Threshold("Last", 300);
        var line = await AddMainLineAsync(db, first, hidden, last);

        var context = db.Contexts.Where(x => x.Id == _context);
        var summaryQuery = context.Select(AchievementLineMappers.MapLineCatalogExpression(db, false));
        summaryQuery.ToQueryString().Should().NotContain("AchievementLineCheckpoints");
        var summary = await summaryQuery.SingleAsync();
        var checkpoints = await context.Select(AchievementLineMappers.MapLineCatalogExpression(db, true)).SingleAsync();

        summary.Lines.Should().ContainSingle().Which.CheckpointIds.Should().BeNull();
        checkpoints.MainLineId.Should().Be(line.Id);
        checkpoints.Lines.Should().ContainSingle().Which.CheckpointIds.Should().Equal(first.Id, last.Id);
    }

    [Test]
    public async Task DiscordProgress_ShouldKeepHiddenCheckpointsAndRoleBindings()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var visible = Threshold("Public", 100);
        var hiddenEarned = Threshold("Hidden earned", 200);
        hiddenEarned.HideUntilEarned = true;
        var hiddenUnearned = Threshold("Hidden unearned", 300);
        hiddenUnearned.HideUntilEarned = true;
        var roleId = DiscordRoleId.TryCreate(123).Value;
        hiddenUnearned.DiscordBindings = new AchievementDiscordBindings(roleId);
        await AddMainLineAsync(db, visible, hiddenEarned, hiddenUnearned);
        db.MemberAchievementStats.Add(Stat(hiddenEarned));
        await db.SaveChangesAsync();

        var progress = await db.ContextMembers
            .Where(member => member.ContextId == _context && member.PlayerId == _player)
            .AsSingleQuery().Select(AchievementStatMappers.MapDiscordProgressExpression(db)).SingleAsync();

        progress.MainCheckpointId.Should().Be(hiddenEarned.Id);
        progress.Achievements.Should().BeEquivalentTo(new[]
        {
            new DiscordAchievementState(hiddenEarned.Id, null, true),
            new DiscordAchievementState(hiddenUnearned.Id, roleId, false)
        });
    }

    private static XpThresholdAchievement Threshold(string name, float xp)
        => new(default, _context, new AchievementInfo(name, Color.White), default, default, Xp.CreateUnsafe(xp).Value);

    private static MemberAchievementStat Stat(Achievement achievement) => new()
    {
        GuildId = _guild, ContextId = _context, PlayerId = _player, AchievementId = achievement.Id, IsEarned = true
    };

    private static async Task<AchievementLine> AddMainLineAsync(ServerDbContext db, params Achievement[] checkpoints)
    {
        var line = new AchievementLine { ContextId = _context, Name = "Overall" };
        db.Achievements.AddRange(checkpoints);
        db.AchievementLines.Add(line);
        await db.SaveChangesAsync();

        db.ContextMainAchievementLines.Add(new ContextMainAchievementLine { ContextId = _context, LineId = line.Id });
        db.AchievementLineCheckpoints.AddRange(checkpoints.Select((checkpoint, position) =>
            new AchievementLineCheckpoint
            {
                ContextId = _context, LineId = line.Id, AchievementId = checkpoint.Id, Position = position
            }));
        await db.SaveChangesAsync();
        return line;
    }

    private static MemberAchievementProgressService CreateService(ServerDbContext db, IServiceProvider services)
        => new(db, new AchievementProfileService(db,
                new AchievementService(db, new BackgroundTaskQueue(1),
                    services.GetRequiredService<IServiceScopeFactory>())),
            new AchievementQueries(db), services.GetRequiredService<AchievementPoolCounts>());
}