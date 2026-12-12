using System.Net;
using System.Text;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Achievements.Lines;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.LegacyGS.Pipelines;
using GuildSaber.Api.Features.MapRequests;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Features.Songs;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatSaver;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.LegacyGuildSaber;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Common.UnitTests.Features.Songs;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Contexts;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions.PlayModes;
using GuildSaber.Database.Models.Server.Songs;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;

namespace GuildSaber.Common.UnitTests.Features.LegacyGS;

public class LegacyGuildSaberMapImportTests
{
    private const string CategoryDefinition =
        """{"id":42,"guildId":2,"name":"Jumps","description":"","logo":""}""";

    private const string OtherCategoryDefinition =
        """{"id":43,"guildId":2,"name":"Speed","description":"","logo":""}""";

    private const string LegacyMapDefinition =
        """
        {
          "mapId":1, "mapName":"Fixture", "mapSubName":null, "mapAuthorName":null, "mapper":null,
          "beatSaverId":"abc", "beatSaverHash":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
          "coverURL":"", "isAutoMapped":false, "bpm":100, "duration":10, "unixUploadedTime":null,
          "difficulties":[{
            "gameModeValue":0, "gameModeName":"Standard", "beatSaverDifficultyValue":9,
            "beatSaverDifficultyName":"ExpertPlus", "difficultyId":1, "levelId":1, "guildCategoryId":null,
            "maxScore":1000, "noteJumpSpeed":10, "noteCount":10, "bombCount":0, "obstacleCount":0,
            "notesPerSecond":1, "seconds":10, "minScoreRequirement":0, "prohibitedModifiers":"",
            "mandatoryModifiers":"", "requirements":0, "passWeight":1, "accWeight":1, "pureWeight":1,
            "unixRankedTime":"0", "unixEditedTime":"0", "hasBestReplay":false, "replayViewerURL":null,
            "bestReplayPlayerId":null
          }]
        }
        """;

    private static readonly GuildId _guild = new(2);
    private static readonly ContextId _context = new(2);

    private sealed class LegacySource : HttpMessageHandler
    {
        public string CategoriesJson { get; set; } = "[]";
        public string LevelsJson { get; set; } = "[]";
        public string? Map { get; set; }
        public string? CatalogOverride { get; init; }
        public int MapRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            var json = path.Contains("categories", StringComparison.Ordinal) ? CategoriesJson : LevelsJson;
            if (path.Contains("rankedmaps", StringComparison.Ordinal))
            {
                MapRequests++;
                var map = Map;
                var count = map is null ? 0 : 1;
                json = CatalogOverride ??
                       $$$"""{"rankedMaps":[{{{map}}}],"metadata":{"page":1,"maxPage":1,"countPerPage":10,"totalCount":{{{count}}}}}""";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class VersionSource(SongHash hash) : HttpMessageHandler
    {
        public int Lookups { get; private set; }
        public SongHash Hash { get; set; } = hash;
        public string Key { get; set; } = "abc";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == $"/maps/hash/{Hash}")
            {
                Lookups++;
                var map = SongTestData.CreateBeatMap(Hash, EDifficulty.ExpertPlus);
                map.Id = BeatSaverKey.TryCreate(Key).Value;
                var latest = SongHash.TryCreate(new string('f', SongHash.ExactLength)).Value;
                map.Versions.Add(SongTestData.CreateBeatMap(latest, EDifficulty.ExpertPlus).Versions.Single());
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = JsonContent.Create(map) });
            }

            if (path == $"/leaderboards/hash/{Hash}")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(SongTestData.CreateBeatLeaderResponse(Hash, EDifficulty.ExpertPlus))
                });

            if (path.StartsWith("/api/v2/leaderboards/", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            throw new InvalidOperationException($"Unexpected request for {path}.");
        }
    }

    private static ServiceProvider ImportServices(PointCurveTestDatabase database, HttpClient legacy,
                                                  HttpClient upstream)
        => new ServiceCollection()
            .AddLogging()
            .AddHybridCache().Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IBackgroundTaskQueue>(new BackgroundTaskQueue(10))
            .AddSingleton<IHeavyBackgroundTaskQueue>(new HeavyBackgroundTaskQueue(10))
            .AddSingleton(new LegacyGuildSaberApi(legacy))
            .AddSingleton(new BeatSaverApi(upstream))
            .AddSingleton(new BeatLeaderApi(upstream))
            .AddSingleton(new ScoreSaberApi(upstream))
            .AddSingleton(Options.Create(new RankedMapSettings
            {
                DefaultSettings = new RankedMapDefaultSettings { MaxRankedMapCount = 10 },
                BoostSettings = new RankedMapBoostSettings()
            }))
            .AddScoped(_ => database.CreateContext(retry: true))
            .AddScoped<AchievementService>()
            .AddGuildMembersFeature()
            .AddPointCurvesFeature()
            .AddMapRequestsFeature()
            .AddRankedMapsFeature()
            .AddSongsFeature()
            .AddScoped<HmdResolverService>()
            .AddScoped<ControllerResolverService>()
            .AddTransient<ScoreAddOrUpdatePipeline>()
            .AddTransient<LegacyGuildSaberMapImportPipeline>()
            .BuildServiceProvider();

    private static async Task ImportAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LegacyGuildSaberMapImportPipeline>()
            .ExecuteAsync(_guild, _context, default);
    }

    [Test]
    public async Task LegacyImport_ShouldRankOnlyTheAdvertisedHashInBothContexts()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await db.RankedMaps.ExecuteDeleteAsync();
        await db.MapRequestThreads.ExecuteDeleteAsync();
        await db.SongDifficulties.ExecuteDeleteAsync();
        await db.Songs.ExecuteDeleteAsync();
        var target = new ContextId(3);
        db.AddRange(
            new Context
            {
                Id = target, GuildId = _guild, Type = Context.EContextType.Tournament,
                Info = new ContextInfo("Target", "")
            },
            new ContextSync { GuildId = _guild, SourceContextId = _context, TargetContextId = target });
        await db.SaveChangesAsync();

        var hash = SongHash.TryCreate(new string('a', SongHash.ExactLength)).Value;
        var source = new LegacySource { LevelsJson = Levels(20), Map = LegacyMapDefinition };
        var versions = new VersionSource(hash) { Key = "def" };
        using var legacy = new HttpClient(source);
        using var upstream = new HttpClient(versions) { BaseAddress = new Uri("https://maps.test/") };
        await using var services = ImportServices(database, legacy, upstream);

        await ImportAsync(services);
        (await db.MapProposals.AnyAsync()).Should().BeFalse();
        (await db.Songs.AnyAsync()).Should().BeFalse();

        versions.Key = "abc";
        await ImportAsync(services);
        (await db.RankedMaps.Select(x => x.ContextId).ToArrayAsync()).Should().BeEquivalentTo([_context, target]);
        (await db.MapVersions.Select(x => x.Song.Hash).ToArrayAsync()).Should().Equal(hash, hash);

        versions.Hash = SongHash.TryCreate(new string('b', SongHash.ExactLength)).Value;
        source.Map = LegacyMapDefinition.Replace(hash, versions.Hash, StringComparison.Ordinal);
        await ImportAsync(services);

        var rankings = await db.RankedMaps.Select(x => x.MapVersions.OrderBy(v => v.Order)
            .Select(v => v.Song.Hash).ToArray()).ToArrayAsync();
        rankings.Should().HaveCount(2);
        foreach (var ranking in rankings)
            ranking.Should().Equal(versions.Hash, hash);
        versions.Lookups.Should().Be(3);
    }

    private static async Task<(Song Song, RankedMap Map)> PrepareLegacyRankingAsync(ServerDbContext db)
    {
        var original = await db.Songs.AsTracking().SingleAsync();
        original.BeatSaverKey = BeatSaverKey.TryCreate("abc").Value;
        var map = await db.RankedMaps.AsTracking().SingleAsync();
        map.Requirements = new RankedMapRequirements(false, false, null, 0, 0, null);
        await db.SaveChangesAsync();
        await db.MapRequestThreads.ExecuteUpdateAsync(x => x.SetProperty(thread => thread.IsLegacyImport, true));
        return (original, map);
    }

    [Test]
    public async Task LegacyImport_ShouldPromoteTheStandardPlayModeWhenVersionsShareAHash()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var (song, map) = await PrepareLegacyRankingAsync(db);
        var standard = await db.MapVersions.AsTracking().SingleAsync();
        standard.Order = 1;
        var alternate = new PlayMode { Id = new PlayMode.PlayModeId(2), Name = "Alternate" };
        db.AddRange(alternate, new MapVersion
        {
            RankedMapId = map.Id, SongId = song.Id, SongDifficultyId = standard.SongDifficultyId,
            PlayModeId = alternate.Id, AddedAt = standard.AddedAt, Order = 0
        });
        await db.SaveChangesAsync();

        var source = new LegacySource { LevelsJson = Levels(20), Map = LegacyMapDefinition };
        var versions = new VersionSource(song.Hash);
        using var legacy = new HttpClient(source);
        using var upstream = new HttpClient(versions) { BaseAddress = new Uri("https://maps.test/") };
        await using var services = ImportServices(database, legacy, upstream);

        await ImportAsync(services);

        (await db.MapVersions.OrderBy(x => x.Order).Select(x => x.PlayModeId).ToArrayAsync())
            .Should().Equal(standard.PlayModeId, alternate.Id);
        versions.Lookups.Should().Be(0);
    }

    [Test]
    public async Task LegacyImport_ShouldPromoteTheNewHashAndKeepThePreviousVersion()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var (original, map) = await PrepareLegacyRankingAsync(db);
        var songs = $"\"{nameof(db.Songs)}\"";
        var difficulties = $"\"{nameof(db.SongDifficulties)}\"";
        await db.Database.ExecuteSqlAsync(
            $"""
             SELECT setval(pg_get_serial_sequence({songs}, {nameof(Song.Id)}), 1);
             SELECT setval(pg_get_serial_sequence({difficulties}, {nameof(SongDifficulty.Id)}), 1);
             """);

        var oldVersion = await db.MapVersions.SingleAsync();
        var score = await database.AddScoreAsync(1, 900);
        var updated = SongHash.TryCreate(new string('b', SongHash.ExactLength)).Value;
        var source = new LegacySource
        {
            LevelsJson = Levels(20),
            Map = LegacyMapDefinition.Replace(original.Hash, updated, StringComparison.Ordinal)
        };
        var versions = new VersionSource(updated);
        using var legacy = new HttpClient(source);
        using var upstream = new HttpClient(versions) { BaseAddress = new Uri("https://maps.test/") };
        await using var services = ImportServices(database, legacy, upstream);

        await ImportAsync(services);
        var hashes = await db.MapVersions.OrderBy(x => x.Order).Select(x => x.Song.Hash).ToArrayAsync();
        hashes.Should().Equal(updated, original.Hash);
        (await db.RankedMaps.SingleAsync()).Id.Should().Be(map.Id);
        (await db.MapRequestThreads.SingleAsync()).Id.Should().Be(map.ThreadId);
        (await db.MapVersions.SingleAsync(x => x.Order == 1)).AddedAt.Should().Be(oldVersion.AddedAt);
        (await db.RankedScores.SingleAsync()).ScoreId.Should().Be(score.Id);
        (await db.SongDifficulties.SingleAsync(x => x.Song.Hash == updated)).BLLeaderboardId.Should().NotBeNull();

        source.Map = source.Map.Replace(updated, updated.ToString().ToUpperInvariant(), StringComparison.Ordinal)
            .Replace("abc", "ABC", StringComparison.Ordinal);
        await ImportAsync(services);
        (await db.MapProposals.OfType<AcceptedProposal>().CountAsync()).Should().Be(1);

        // A retry of an older draft would strip the newly accepted leaderboard on rollback.
        db.MapProposals.Add(new DraftProposal
        {
            ThreadId = map.ThreadId, CreatedAt = oldVersion.AddedAt,
            Change = new MapProposalChange.Rank
            {
                Requirements = map.Requirements,
                Rating = new MapProposalRating { AccStar = map.Rating.AccStar, DiffStar = map.Rating.DiffStar },
                MapVersions =
                [
                    new MapProposalVersion
                    {
                        SongDifficultyId = oldVersion.SongDifficultyId, PlayModeId = oldVersion.PlayModeId,
                        PlayModeName = "Standard", Order = 0
                    }
                ]
            }
        });
        await db.SaveChangesAsync();
        source.Map = LegacyMapDefinition;
        await ImportAsync(services);
        (await db.MapVersions.OrderBy(x => x.Order).Select(x => x.Song.Hash).ToArrayAsync())
            .Should().Equal(original.Hash, updated);
        versions.Lookups.Should().Be(1);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task UnboundImportedMaps_ShouldKeepTheirCategoryWhenTheSourceHasNoCategories(bool mapStillRanked)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var source = new LegacySource { LevelsJson = Levels(5), Map = mapStillRanked ? LegacyMapDefinition : null };
        using var http = new HttpClient(source);
        var (pipeline, _) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());
        var category = new Category
        {
            ContextId = _context,
            GuildId = _guild,
            Info = CategoryInfo.TryCreate("Jumps", "Previously imported category").Value
        };
        var map = await db.RankedMaps.AsTracking().Include(x => x.Categories).SingleAsync();
        map.Categories.Add(category);
        var song = await db.Songs.AsTracking().SingleAsync();
        song.BeatSaverKey = BeatSaverKey.TryCreate("abc").Value;
        await db.SaveChangesAsync();
        await db.MapRequestThreads.ExecuteUpdateAsync(x => x.SetProperty(thread => thread.IsLegacyImport, true));

        await pipeline.ExecuteAsync(_guild, _context, default);

        source.MapRequests.Should().Be(1);
        (await db.RankedMaps.SelectMany(x => x.Categories.Select(tag => tag.Id)).SingleAsync()).Should()
            .Be(category.Id);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyImport_ShouldKeepUnseenRankingsWhenDefinitionsAreMissing(bool missingLevel)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await db.MapRequestThreads.ExecuteUpdateAsync(x => x.SetProperty(thread => thread.IsLegacyImport, true));
        await using var services = new ServiceCollection().BuildServiceProvider();
        using var http = new HttpClient(new LegacySource
        {
            LevelsJson = missingLevel ? "[]" : Levels(20),
            Map = LegacyMapDefinition.Replace("\"guildCategoryId\":null", "\"guildCategoryId\":42",
                StringComparison.Ordinal)
        });
        var (pipeline, _) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());

        await pipeline.ExecuteAsync(_guild, _context, default);

        (await db.RankedMaps.CountAsync()).Should().Be(1);
        (await db.MapProposals.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task LegacyCategories_ShouldReuseNamesInTheirContextAndCreateMissingCategories()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var source = new LegacySource
        {
            CategoriesJson = Categories($"{CategoryDefinition},{OtherCategoryDefinition}"), LevelsJson = Levels(5)
        };
        using var http = new HttpClient(source);
        var (pipeline, _) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());
        var category = new Category
        {
            ContextId = _context,
            GuildId = _guild,
            Info = CategoryInfo.TryCreate("Jumps", "Previously imported category").Value
        };
        var otherContext = new ContextId(3);
        var otherCategory = new Category
        {
            ContextId = otherContext,
            GuildId = _guild,
            Info = CategoryInfo.TryCreate("Speed", "Another context's category").Value
        };
        db.AddRange(new Context
        {
            Id = otherContext,
            GuildId = _guild,
            Type = Context.EContextType.Tournament,
            Info = new ContextInfo("Other", "")
        }, otherCategory);
        var map = await db.RankedMaps.AsTracking().Include(x => x.Categories).SingleAsync();
        map.Categories.Add(category);
        await db.SaveChangesAsync();
        await db.MapRequestThreads.ExecuteUpdateAsync(x => x.SetProperty(thread => thread.IsLegacyImport, true));

        var legacyId = new LegacyCategoryId(42);
        var speedId = new LegacyCategoryId(43);
        var imported = await pipeline.SyncLegacyDefinitionsAsync(_guild, _context, default);
        imported!.Value.Categories[legacyId].Id.Should().Be(category.Id);
        var speed = imported.Value.Categories[speedId];
        speed.Id.Should().NotBe(otherCategory.Id);
        speed.ContextId.Should().Be(_context);
        (await db.Categories.SingleAsync(x => x.Id == otherCategory.Id)).LegacyCategoryId.Should().BeNull();

        var renamedCategory = CategoryDefinition.Replace("Jumps", "Renamed jumps", StringComparison.Ordinal);
        source.CategoriesJson = Categories($"{renamedCategory},{OtherCategoryDefinition}");
        var retried = await pipeline.SyncLegacyDefinitionsAsync(_guild, _context, default);
        retried!.Value.Categories[legacyId].Id.Should().Be(category.Id);
        retried.Value.Categories[speedId].Id.Should().Be(speed.Id);
        (await db.Categories.CountAsync(x => x.ContextId == _context)).Should().Be(2);
        (await db.RankedMaps.SelectMany(x => x.Categories.Select(tag => tag.Id)).SingleAsync()).Should()
            .Be(category.Id);
        var persisted = await db.Categories.SingleAsync(x => x.Id == category.Id);
        persisted.LegacyCategoryId.Should().Be(legacyId);
        persisted.Info.Name.ToString().Should().Be("Renamed jumps");
    }

    [Test]
    [Arguments(true, null)]
    [Arguments(false, null)]
    [Arguments(true, "null")]
    [Arguments(true, """{"rankedMaps":[],"metadata":{"page":1,"maxPage":1,"countPerPage":10,"totalCount":1}}""")]
    public async Task LegacyImport_ShouldRemoveUnseenRankingsOnlyAfterACompleteCatalog(
        bool connected, string? incompleteCatalog)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        await using var db = database.CreateContext(retry: true);
        await using var services = new ServiceCollection().BuildServiceProvider();
        var source = new LegacySource
        {
            CategoriesJson = Categories(CategoryDefinition), LevelsJson = Levels(5), CatalogOverride = incompleteCatalog
        };
        using var http = new HttpClient(source);
        var (pipeline, _) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());
        var target = new ContextId(3);
        var previousXp = Xp.TryCreate(5).Value;
        var map = await db.RankedMaps.SingleAsync();
        await db.MapRequestThreads.ExecuteUpdateAsync(x => x.SetProperty(thread => thread.IsLegacyImport, true));
        db.AddRange(
            new Context
            {
                Id = target, GuildId = _guild, Type = Context.EContextType.Tournament,
                Info = new ContextInfo("Target", "")
            },
            new ContextMember { GuildId = _guild, ContextId = target, PlayerId = new PlayerId(1), Xp = previousXp },
            new RankedMap
            {
                Id = new RankedMapId(2), GuildId = _guild, ContextId = target,
                Info = map.Info, Rating = map.Rating, Requirements = map.Requirements,
                Thread = new MapRequestThread
                {
                    Id = new MapRequestThreadId(2), ContextId = target, SourceThreadId = map.ThreadId,
                    CreatedAt = map.Info.CreatedAt
                }
            });
        if (connected)
            db.ContextSyncs.Add(new ContextSync
                { GuildId = _guild, SourceContextId = _context, TargetContextId = target });
        await db.SaveChangesAsync();

        await pipeline.ExecuteAsync(_guild, _context, default);

        if (incompleteCatalog is not null)
        {
            (await db.RankedMaps.Select(x => x.ContextId).ToArrayAsync()).Should().BeEquivalentTo([_context, target]);
            return;
        }

        (await db.RankedMaps.AnyAsync(x => x.ContextId == _context)).Should().BeFalse();
        (await db.RankedMaps.AnyAsync(x => x.ContextId == target)).Should().Be(!connected);
        (await db.MapRequestThreads.CountAsync()).Should().Be(2);
        (await db.Achievements.AnyAsync(x => x.ContextId == target)).Should().BeFalse();
        (await db.AchievementLines.AnyAsync(x => x.ContextId == target)).Should().BeFalse();
        var member = await db.ContextMembers.SingleAsync(x => x.ContextId == target);
        member.Xp.Should().Be(connected ? null : previousXp);
        var categories = db.Categories.Where(x => x.ContextId == target);
        (await categories.AnyAsync()).Should().Be(connected);
        if (!connected) return;

        var category = await db.Categories.SingleAsync(x => x.ContextId == _context);
        var copy = await categories.SingleAsync();
        copy.SourceCategoryId.Should().Be(category.Id);
        copy.LegacyCategoryId.Should().BeNull();
        copy.Info.Should().Be(category.Info);
        source.CategoriesJson = Categories(CategoryDefinition.Replace("Jumps", "Tech", StringComparison.Ordinal));
        await pipeline.SyncLegacyDefinitionsAsync(_guild, _context, default);
        (await categories.SingleAsync(x => x.Id == copy.Id)).Info.Name.ToString().Should().Be("Tech");
    }

    [Test]
    public async Task LegacyImport_ShouldSkipADefaultContextReceivingRankings()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var source = new LegacySource { CategoriesJson = Categories(CategoryDefinition), LevelsJson = Levels(5) };
        using var http = new HttpClient(source);
        var (pipeline, _) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());
        var other = new ContextId(3);
        db.AddRange(
            new Context
            {
                Id = other, GuildId = _guild, Type = Context.EContextType.Tournament,
                Info = new ContextInfo("Source", "")
            },
            new ContextSync { GuildId = _guild, SourceContextId = other, TargetContextId = _context });
        await db.SaveChangesAsync();

        await pipeline.ExecuteAsync(_guild, _context, default);

        source.MapRequests.Should().Be(0);
        (await db.Categories.AnyAsync()).Should().BeFalse();
        (await db.Achievements.AnyAsync()).Should().BeFalse();
        (await db.RankedMaps.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task LegacyLineHistory_ShouldSurviveDeletionAndAllowTheFirstEligibleLevel()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var source = new LegacySource { LevelsJson = Levels(100) };
        using var http = new HttpClient(source);
        var (pipeline, achievements) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());
        (await pipeline.SyncLegacyDefinitionsAsync(_guild, _context, default)).Should().NotBeNull();
        (await db.AchievementLines.AnyAsync()).Should().BeFalse();

        source.LevelsJson = Levels(99);
        (await pipeline.SyncLegacyDefinitionsAsync(_guild, _context, default)).Should().NotBeNull();
        var line = await db.AchievementLines.SingleAsync();
        (await db.ContextMainAchievementLines.SingleAsync()).LineId.Should().Be(line.Id);
        var achievement = await db.Achievements.SingleAsync();

        (await new AchievementLineService(db, achievements).DeleteAsync(_context, line.Id, default))
            .Should().BeOfType<AchievementService.DeletionResult.Deleted>();

        (await achievements.DeleteAsync(_context, achievement.Id, default))
            .Should().BeOfType<AchievementService.DeletionResult.Deleted>();

        (await pipeline.SyncLegacyDefinitionsAsync(_guild, _context, default)).Should().NotBeNull();
        (await db.LegacyAchievementLineImports.SingleAsync()).LegacyCategoryId.Should().Be(new LegacyCategoryId(0));
        (await db.AchievementLines.AnyAsync()).Should().BeFalse();
        (await db.ContextMainAchievementLines.AnyAsync()).Should().BeFalse();
    }

    [Test]
    [Arguments(
        """[{"id":0,"guildId":2,"name":"Reserved","description":"","logo":""}]""",
        1, false)]
    [Arguments("[" + CategoryDefinition + "," + CategoryDefinition + "]", 1, false)]
    [Arguments("[" + CategoryDefinition + "]", 1, true)]
    [Arguments("[" + CategoryDefinition + "]", -1, false)]
    [Arguments("""[{"id":42,"guildId":3,"name":"Jumps","description":"","logo":""}]""", 1, false)]
    [Arguments("[null]", 1, false)]
    public async Task InvalidSourceIds_ShouldLeaveBothCategoriesAndAchievementsUntouched(
        string categories, int levelId, bool duplicateLevel)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        await using var services = new ServiceCollection().BuildServiceProvider();
        var source = new LegacySource { CategoriesJson = categories, LevelsJson = Levels(5, levelId, duplicateLevel) };
        using var http = new HttpClient(source);
        var (pipeline, _) = CreatePipeline(db, http, services.GetRequiredService<IServiceScopeFactory>());

        await pipeline.ExecuteAsync(_guild, _context, default);

        source.MapRequests.Should().Be(0);
        (await db.Categories.AnyAsync()).Should().BeFalse();
        (await db.Achievements.AnyAsync()).Should().BeFalse();
        (await db.AchievementLines.AnyAsync()).Should().BeFalse();
        (await db.MemberPointStats.AnyAsync()).Should().BeFalse();
    }

    private static (LegacyGuildSaberMapImportPipeline Pipeline, AchievementService Achievements) CreatePipeline(
        ServerDbContext db, HttpClient http, IServiceScopeFactory scopeFactory)
    {
        var achievements = new AchievementService(db, new BackgroundTaskQueue(10), scopeFactory);
        var memberStats = new MemberStatsPipeline(db,
            new MemberPointStatsPipeline(db, NullLogger<MemberPointStatsPipeline>.Instance),
            new MemberAchievementStatsPipeline(db, NullLogger<MemberAchievementStatsPipeline>.Instance));
        return (new LegacyGuildSaberMapImportPipeline(
            db, new LegacyGuildSaberApi(http), null!, null!, null!, null!, memberStats, achievements,
            NullLogger<LegacyGuildSaberMapImportPipeline>.Instance), achievements);
    }

    private static string Categories(string category) => $"[{category}]";

    private static string Levels(int stars, int id = 1, bool duplicate = false)
    {
        var definition =
            $$"""{"id":{{id}},"guildId":2,"levelNumber":{{stars}},"useName":false,"name":"","defaultWeight":1,"discordRoleId":null,"description":null,"color":0}""";
        return duplicate ? $"[{definition},{definition}]" : $"[{definition}]";
    }
}