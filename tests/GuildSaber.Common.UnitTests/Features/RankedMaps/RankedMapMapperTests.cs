using System.Data.Common;
using System.Drawing;
using System.Security.Claims;
using AwesomeAssertions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Songs;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using LinqKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.RankedMaps;

public class RankedMapMapperTests
{
    private sealed class PageReads : DbCommandInterceptor
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _count) == 1)
            {
                Started.SetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    private sealed class MapReads : DbCommandInterceptor
    {
        public List<string> Statements { get; } = [];

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            Statements.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private static ServiceProvider CreateServices(PointCurveTestDatabase database, DbCommandInterceptor? reads = null)
        => new ServiceCollection()
            .AddScoped(_ => database.CreateContext(reads))
            .AddHybridCache().Services
            .BuildServiceProvider();

    private static RankedMapQueries CreateQueries(ServerDbContext db, IServiceProvider services)
        => new(db, services.GetRequiredService<HybridCache>(), services.GetRequiredService<IServiceScopeFactory>());

    [Test]
    public async Task MapPage_ShouldShareOnlyConcurrentPublicReadsAndAllowOneViewerToCancel()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var reads = new PageReads();
        await using var services = CreateServices(database, reads);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var token = timeout.Token;
        var cache = services.GetRequiredService<HybridCache>();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var filters = new RankedMapRequests.Filters(BpmFrom: 0, BpmTo: 800, IncludeMapsWithoutScore: true);
        var page = new RankedMapQueries.MapPage(new ContextId(2), filters, 1, 20,
            RankedMapRequests.ERankedMapSorter.DifficultyStar, EOrder.Asc);

        var snapshot = await database.Context.CurrentSnapshot().SingleAsync(token);
        var first = page.ReadPublicAsync(snapshot, cache, scopes, cancelled.Token).AsTask();
        await reads.Started.Task.WaitAsync(token);
        var second = page.ReadPublicAsync(snapshot, cache, scopes, token).AsTask();
        await cancelled.CancelAsync();
        reads.Release.SetResult();

        Func<Task> waitForCancelled = () => first;
        await waitForCancelled.Should().ThrowAsync<OperationCanceledException>();
        (await second).Data.Should().ContainSingle();
        reads.Count.Should().Be(2);

        await page.ReadAsync(database.Context, new PlayerId(1), cache, scopes, token);
        reads.Count.Should().Be(4);
    }

    [Test]
    public async Task MapPage_ShouldSeparateFiltersAndBypassSharingForSearchPagingAndPlayerQueries()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var reads = new PageReads();
        await using var services = CreateServices(database, reads);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        var cache = services.GetRequiredService<HybridCache>();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var filters = new RankedMapRequests.Filters(BpmFrom: 0, BpmTo: 800);
        var page = new RankedMapQueries.MapPage(new ContextId(2), filters, 1, 20,
            RankedMapRequests.ERankedMapSorter.DifficultyStar, EOrder.Asc);

        ValueTask<PagedList<RankedMapResponses.RankedMapSimple>> Read(RankedMapQueries.MapPage query)
            => query.ReadAsync(database.Context, new PlayerId(1), cache, scopes, token);

        var first = Read(page);
        await reads.Started.Task.WaitAsync(token);
        var map = await database.Context.RankedMaps.AsTracking().SingleAsync(token);
        map.Requirements = map.Requirements with { NeedConfirmation = true };
        await database.Context.SaveChangesAsync(token);
        (await Read(page)).Data.Single().Requirements.NeedConfirmation.Should().BeTrue();
        (await Read(page with { Filters = filters with { NeedConfirmation = false } })).Data.Should().BeEmpty();
        (await Read(page with { ContextId = new ContextId(3) })).Data.Should().BeEmpty();
        reads.Release.SetResult();
        (await first).Data.Should().ContainSingle();
        reads.Count.Should().Be(6);

        await Read(page with { Page = 2 });
        await Read(page with { SortBy = RankedMapRequests.ERankedMapSorter.RankedScoreTime });
        await Read(page with { Filters = filters with { Search = "Fixture" } });
        var valid = filters with { RankedScoreTypes = RankedScoreRequests.ERankedScoreType.Valid };
        (await Read(page with { Filters = valid })).Data.Should().BeEmpty();
        reads.Count.Should().Be(6);
    }

    [Test]
    public async Task SongSearch_ShouldReadOnlyThePageScoresAndRespectTheViewersCurrentVisibility()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var services = CreateServices(database);
        var db = database.Context;
        var player = new PlayerId(1);
        var context = new ContextId(2);
        var viewer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AuthConstants.PlayerIdClaimType, "1")]));
        var filters = new RankedMapRequests.Filters(Search: new string('A', SongHash.ExactLength));
        var secret = new DiffStarAchievement(new AchievementId(1), context, new AchievementInfo("Secret", Color.Gold),
            default, default, default, 1) { HideUntilEarned = true, PerPassXp = Xp.TryCreate(10).Value };
        var score = await database.AddScoreAsync(1, 500);
        var reads = new MapReads();
        await using var reader = database.CreateContext(reads);

        db.Achievements.Add(secret);
        db.MemberAchievementStats.Add(new MemberAchievementStat
        {
            PlayerId = player, GuildId = new GuildId(2), ContextId = context, AchievementId = secret.Id, IsEarned = true
        });
        db.RankedScores.Add(new ValidRankedScore
        {
            GuildId = new GuildId(2), ContextId = context, RankedMapId = new RankedMapId(1),
            SongDifficultyId = score.SongDifficultyId, PointId = new PointId(3), PlayerId = player,
            ScoreId = score.Id, PrevScoreId = null, IsSelected = true, EffectiveScore = default,
            EditedAt = DateTimeOffset.UtcNow, RawPoints = default, Rank = 1
        });
        await db.SaveChangesAsync();

        async Task<RankedMapResponses.RankedMapWithScores> Read(PlayerId target, ClaimsPrincipal principal)
            => (await RankedMapEndpoints.GetRankedMapsWithScoresAsync(context, target, CreateQueries(reader, services),
                    principal, filters, pageSize: 8, sortBy: RankedMapRequests.ERankedMapSorter.Id, order: EOrder.Desc))
                .Value.Data.Single();

        var anonymous = await Read(player, new ClaimsPrincipal());
        var scoreQuery =
            reads.Statements.Single(sql => sql.Contains("FROM \"RankedScores\"") && sql.Contains("\"Scores\""));
        var scoreFilter = scoreQuery[scoreQuery.LastIndexOf("WHERE", StringComparison.Ordinal)..];

        reads.Statements.Should().HaveCount(3);
        reads.Statements.Count(sql => sql.Contains("\"MapVersions\"")).Should().Be(1);
        scoreFilter.Should().Contain("\"RankedMapId\"").And.Contain("\"ContextId\"")
            .And.Contain("\"PlayerId\"").And.Contain("\"IsSelected\"");
        anonymous.RankedMap.Achievements.Should().BeEmpty();
        anonymous.RankedScores.Should().ContainSingle(x => x.PlayerId == player);

        var revealed = await Read(new PlayerId(2), viewer);
        revealed.RankedScores.Should().BeEmpty();
        revealed.RankedMap.Achievements.Should().ContainSingle(x => x.Id == secret.Id);
        revealed.EstimatedPassXp.Should().Be(secret.PerPassXp);

        await db.MemberAchievementStats.ExecuteDeleteAsync();
        await db.RankedScores.ExecuteDeleteAsync();

        var refreshed = await Read(player, viewer);

        refreshed.RankedScores.Should().BeEmpty();
        refreshed.RankedMap.Achievements.Should().BeEmpty();
        refreshed.EstimatedPassXp.Should().BeNull();
    }

    [Test]
    public async Task RankedScoreFilters_ShouldMatchAnyOrAllCategoriesOfTheRankedMap()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var score = await database.AddScoreAsync(1, 500);
        var db = database.Context;
        var map = await db.RankedMaps.AsTracking().Include(x => x.Categories).SingleAsync();
        var tech = new Category
        {
            GuildId = map.GuildId, ContextId = map.ContextId, Info = CategoryInfo.TryCreate("Tech", "Tech maps").Value
        };
        var speed = new Category
        {
            GuildId = map.GuildId, ContextId = map.ContextId, Info = CategoryInfo.TryCreate("Speed", "Speed maps").Value
        };

        db.Categories.AddRange(tech, speed);
        db.RankedScores.Add(new ValidRankedScore
        {
            GuildId = map.GuildId, ContextId = map.ContextId, RankedMapId = map.Id,
            SongDifficultyId = score.SongDifficultyId, PointId = new PointId(3), PlayerId = score.PlayerId,
            ScoreId = score.Id, PrevScoreId = null, IsSelected = true, EffectiveScore = default,
            EditedAt = DateTimeOffset.UtcNow, RawPoints = default, Rank = 1
        });
        await db.SaveChangesAsync();

        var any = new RankedScoreRequests.Filters(CategoryIds: [speed.Id, tech.Id]);
        var all = any with { MatchAnyCategory = false };

        Task<bool> Matches(RankedScoreRequests.Filters filters)
        {
            return db.RankedScores.ApplyFilters(filters).AnyAsync();
        }

        (await Matches(default)).Should().BeTrue();
        (await Matches(new RankedScoreRequests.Filters(CategoryIds: []))).Should().BeTrue();
        (await Matches(any)).Should().BeFalse();

        map.Categories.Add(tech);
        await db.SaveChangesAsync();

        (await Matches(any)).Should().BeTrue();
        (await Matches(all)).Should().BeFalse();
        (await Matches(any with { CategoryIds = [speed.Id] })).Should().BeFalse();

        map.Categories.Add(speed);
        await db.SaveChangesAsync();

        (await Matches(all)).Should().BeTrue();
    }

    [Test]
    public async Task SongSearch_ShouldMatchUppercaseHashesWithoutCastingTheIndexedColumn()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var filters = new RankedMapRequests.Filters(Search: new string('A', SongHash.ExactLength));
        var matches = db.RankedMaps.ApplyFilters(filters, new PlayerId(1));

        matches.ToQueryString().Should().NotContain("\"Hash\"::text");
        (await matches.Select(map => map.Id).SingleAsync()).Should().Be(new RankedMapId(1));
        (await db.RankedMaps.ApplyFilters(filters with { Search = new string('-', SongHash.ExactLength) }, null)
            .AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task RankedMaps_ShouldDisplayAndSortByThePrimaryVersionAfterARevision()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var services = CreateServices(database);
        var db = database.Context;
        var map = await db.RankedMaps.AsTracking()
            .Include(x => x.MapVersions).ThenInclude(x => x.Song)
            .Include(x => x.MapVersions).ThenInclude(x => x.SongDifficulty)
            .SingleAsync();
        var previous = map.MapVersions.Single();
        previous.Order = 1;
        var updated = new Song
        {
            Id = new Song.SongId(2), Hash = SongHash.TryCreate(new string('b', SongHash.ExactLength)).Value,
            UploadedAt = previous.Song.UploadedAt.AddDays(1),
            Info = previous.Song.Info with { SongName = "Updated" }
        };
        var difficulty = new SongDifficulty
        {
            Id = new SongDifficulty.SongDifficultyId(2), SongId = updated.Id,
            GameModeId = previous.SongDifficulty.GameModeId, Difficulty = previous.SongDifficulty.Difficulty,
            Stats = previous.SongDifficulty.Stats with { }
        };
        db.AddRange(updated, difficulty, new MapVersion
        {
            RankedMapId = map.Id, SongId = updated.Id, SongDifficultyId = difficulty.Id,
            PlayModeId = previous.PlayModeId, AddedAt = updated.UploadedAt, Order = 0
        });

        // Keep a second ranking on the original song so both sort keys differ only after promotion.
        var other = new RankedMap
        {
            Id = new RankedMapId(2), GuildId = map.GuildId, ContextId = map.ContextId,
            ThreadId = new MapRequestThreadId(2), Info = map.Info with { }, Rating = map.Rating with { },
            Requirements = map.Requirements with { }
        };
        db.AddRange(other, new MapRequestThread
        {
            Id = other.ThreadId, ContextId = other.ContextId, CreatedAt = other.Info.CreatedAt
        }, new MapVersion
        {
            RankedMapId = other.Id, SongId = previous.SongId, SongDifficultyId = previous.SongDifficultyId,
            PlayModeId = previous.PlayModeId, AddedAt = previous.AddedAt
        });
        await db.SaveChangesAsync();

        var byName = await db.RankedMaps.AsSplitQuery()
            .ApplySortOrder(RankedMapRequests.ERankedMapSorter.Name, EOrder.Asc, null)
            .Select(RankedMapMappers.MapRankedMapSimpleExpression()).ToArrayAsync();
        var byUpload = await db.RankedMaps.AsSplitQuery()
            .ApplySortOrder(RankedMapRequests.ERankedMapSorter.MapUploadTime, EOrder.Asc, null)
            .Select(RankedMapMappers.MapRankedMapExpression()).ToArrayAsync();

        byName.Select(x => x.Id).Should().Equal(other.Id, map.Id);
        byUpload.Select(x => x.Id).Should().Equal(other.Id, map.Id);
        byName[1].Versions.Select(x => x.Song.Hash).Should().Equal(updated.Hash, previous.Song.Hash);
        byUpload[1].Versions.Select(x => x.Song.Hash).Should().Equal(updated.Hash, previous.Song.Hash);

        var filters = new RankedMapRequests.Filters(Search: previous.Song.Hash);

        async Task<PagedList<RankedMapResponses.RankedMapWithScores>> ReadPage(int page)
            => (await RankedMapEndpoints.GetRankedMapsWithScoresAsync(map.ContextId, new PlayerId(1),
                CreateQueries(db, services),
                new ClaimsPrincipal(), filters, page, 1, RankedMapRequests.ERankedMapSorter.Name)).Value;

        var first = await ReadPage(1);
        var second = await ReadPage(2);
        var pastEnd = await ReadPage(int.MaxValue);

        first.TotalCount.Should().Be(2);
        first.Data.Single().RankedMap.Id.Should().Be(other.Id);
        second.Data.Single().RankedMap.Versions.Select(x => x.Song.Hash).Should()
            .Equal(updated.Hash, previous.Song.Hash);
        pastEnd.Data.Should().BeEmpty();
        pastEnd.TotalCount.Should().Be(2);
    }

    [Test]
    public async Task PassEstimate_ShouldUseVisibleMatchingRewardsAndCountEachMapOnce()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var player = new PlayerId(1);
        var context = new ContextId(2);
        var secret = new DiffStarAchievement(new AchievementId(3), context, new AchievementInfo("Secret", Color.Gold),
            default, default, default, 1) { HideUntilEarned = true, PerPassXp = Xp.TryCreate(100).Value };
        db.Achievements.AddRange(
            new DiffStarAchievement(new AchievementId(1), context, new AchievementInfo("First", Color.Blue), default,
                Xp.TryCreate(50).Value, default, 1) { PerPassXp = Xp.TryCreate(2.5f).Value },
            new DiffStarAchievement(new AchievementId(2), context, new AchievementInfo("Second", Color.Green), default,
                default, default, 5) { PerPassXp = Xp.TryCreate(3).Value },
            new DiffStarAchievement(new AchievementId(4), context, new AchievementInfo("Above this map", Color.White),
                default,
                default, DifficultyStar.CreateUnsafe(21), 1) { PerPassXp = Xp.TryCreate(10).Value },
            secret);
        db.MemberAchievementStats.Add(new MemberAchievementStat
        {
            PlayerId = player, GuildId = new GuildId(2), ContextId = context, AchievementId = secret.Id, IsEarned = true
        });
        await db.SaveChangesAsync();

        Task<RankedMapResponses.RankedMapWithScores> Read(PlayerId? viewer) => db.RankedMaps.AsSplitQuery()
            .Select(RankedMapMappers.MapRankedMapWithScoresExpression(player, AchievementMappers.VisibleTo(db, viewer)))
            .SingleAsync();

        var anonymous = await Read(null);
        anonymous.EstimatedPassXp.Should().Be(Xp.TryCreate(5.5f).Value);
        anonymous.EstimatedPassXpByCategory.Should().BeEmpty();
        anonymous.RankedMap.Achievements.Select(x => x.Info).Should().Equal(
            new AchievementRequests.AchievementInfo("First", Color.Blue.ToArgb()),
            new AchievementRequests.AchievementInfo("Second", Color.Green.ToArgb()));
        anonymous.RankedMap.Achievements[0].CompletionReward!.Amount.Should().Be(Xp.TryCreate(50).Value);
        (await Read(new PlayerId(2))).EstimatedPassXp.Should().Be(anonymous.EstimatedPassXp);

        var revealed = await Read(player);
        revealed.EstimatedPassXp.Should().Be(Xp.TryCreate(105.5f).Value);
        revealed.RankedMap.Achievements.Should().ContainSingle(x => x.Id == secret.Id && x.HideUntilEarned);

        var score = await database.AddScoreAsync(1, 500);
        db.RankedScores.Add(new ValidRankedScore
        {
            GuildId = new GuildId(2), ContextId = context, RankedMapId = new RankedMapId(1),
            SongDifficultyId = new SongDifficulty.SongDifficultyId(1), PointId = new PointId(3),
            PlayerId = player, ScoreId = score.Id, PrevScoreId = null, IsSelected = false, EffectiveScore = default,
            EditedAt = DateTimeOffset.UtcNow, RawPoints = default, Rank = 0
        });
        await db.SaveChangesAsync();

        var replay = await Read(null);
        replay.RankedScores.Should().BeEmpty();
        replay.EstimatedPassXp.Should().BeNull();
        replay.EstimatedPassXpByCategory.Should().BeNull();
    }

    [Test]
    public async Task PassEstimate_ShouldCreditExcludedRewardsOnlyToMatchingCategories()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var services = CreateServices(database);
        var db = database.Context;
        var map = await db.RankedMaps.AsTracking().Include(x => x.Categories).SingleAsync();
        var tech = new Category
        {
            GuildId = map.GuildId, ContextId = map.ContextId, Info = CategoryInfo.TryCreate("Tech", "Tech maps").Value
        };
        var speed = new Category
        {
            GuildId = map.GuildId, ContextId = map.ContextId, Info = CategoryInfo.TryCreate("Speed", "Speed maps").Value
        };
        map.Categories.Add(tech);
        map.Categories.Add(speed);
        db.Achievements.AddRange(
            new DiffStarAchievement(new AchievementId(1), map.ContextId, new AchievementInfo("All", Color.Blue),
                default, default, default, 1)
            {
                PerPassXp = Xp.TryCreate(2.5f).Value,
                CategoryMatch = MapPoolCategoryMatch.AnySelected, PoolCategories = [tech, speed]
            },
            new DiffStarAchievement(new AchievementId(2), map.ContextId, new AchievementInfo("Tech", Color.Green),
                default, default, default, 1)
            {
                PerPassXp = Xp.TryCreate(1.25f).Value, ExcludeFromRankedMaps = true,
                CategoryMatch = MapPoolCategoryMatch.AnySelected, PoolCategories = [tech]
            });
        await db.SaveChangesAsync();

        var result = await db.RankedMaps.AsSplitQuery()
            .Select(RankedMapMappers.MapRankedMapWithScoresExpression(new PlayerId(1),
                AchievementMappers.VisibleTo(db, null)))
            .SingleAsync();

        result.RankedMap.Achievements.Should().ContainSingle(x => x.Id == new AchievementId(1));
        result.EstimatedPassXp.Should().Be(Xp.TryCreate(3.75f).Value);
        result.EstimatedPassXpByCategory.Should().BeEquivalentTo(new[]
        {
            new RankedMapResponses.CategoryPassXp(tech.Id, Xp.TryCreate(3.75f).Value),
            new RankedMapResponses.CategoryPassXp(speed.Id, Xp.TryCreate(2.5f).Value)
        });

        var page = await RankedMapEndpoints.GetRankedMapsWithScoresAsync(map.ContextId, new PlayerId(1),
            CreateQueries(db, services),
            new ClaimsPrincipal(), new RankedMapRequests.Filters(IncludeMapsWithoutScore: true), pageSize: 20);

        page.Value.Data.Single().Should().BeEquivalentTo(result);
    }

    [Test]
    public void DetailedRankedMapProjection_ShouldTranslate()
    {
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql("Host=localhost;Port=1;Database=translation-test;Username=test;Password=test")
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        options.WithExpressionExpanding();

        using var dbContext = new ServerDbContext(options.Options);
        var query = dbContext.RankedMaps
            .Select(RankedMapMappers.MapRankedMapExpression());

        var sql = query.ToQueryString();

        sql.Should().NotBeNullOrWhiteSpace();

        dbContext.RankedMaps.Select(RankedMapMappers.MapRankedMapWithScoresExpression(new PlayerId(1),
                AchievementMappers.VisibleTo(dbContext, null)))
            .ToQueryString().Should().Contain("PerPassXp");
    }

    [Test]
    public void AchievementPlaylistProjections_ShouldTranslate()
    {
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql("Host=localhost;Port=1;Database=translation-test;Username=test;Password=test")
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
        options.WithExpressionExpanding();

        using var dbContext = new ServerDbContext(options.Options);
        var playerId = new PlayerId(1);
        var queries = new[]
        {
            dbContext.Achievements.OfType<PassAchievement>()
                .Select(PlaylistMappers.MapPlaylistExpression(dbContext, null, null)),
            dbContext.Achievements.OfType<PassAchievement>()
                .Select(PlaylistMappers.MapPlaylistPassedScoreExpression(dbContext, playerId, null, null)),
            dbContext.Achievements.OfType<PassAchievement>()
                .Select(PlaylistMappers.MapPlaylistPassedOrPendingScoreExpression(dbContext, playerId, null, null))
        };

        foreach (var query in queries)
            query.ToQueryString().Should().NotBeNullOrWhiteSpace();
    }
}