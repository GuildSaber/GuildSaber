using System.Drawing;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;
using GuildSaber.Api.Features.RankedMaps.Http;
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

namespace GuildSaber.Common.UnitTests.Features.RankedMaps;

public class RankedMapMapperTests
{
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
                default, default, default, 1) { PerPassXp = Xp.TryCreate(2.5f).Value },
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