using System.Data.Common;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.MapRequests.Http;
using GuildSaber.Api.Features.MapRequests.Services;
using GuildSaber.Api.Features.MapRequests.Settings;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Features.Songs;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.BeatSaver;
using GuildSaber.Common.Services.BeatSaver.Models;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions.PlayModes;
using GuildSaber.Database.Models.Server.Songs;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties.GameModes;
using GuildSaber.Database.Models.StrongTypes;
using JetBrains.Annotations;
using LinqKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Color = System.Drawing.Color;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;
using DraftResponse = GuildSaber.Api.Features.MapRequests.Services.MapProposalDraftService.CreateResponse;
using BLResponses = GuildSaber.Common.Services.BeatLeader.Models.Responses;
using SongDifficultyId = GuildSaber.Database.Models.Server.Songs.SongDifficulties.SongDifficulty.SongDifficultyId;
using Player = GuildSaber.Database.Models.Server.Players.Player;
using ScoreSaberPlayer = GuildSaber.Common.Services.ScoreSaber.Models.Responses.Player;

namespace GuildSaber.Common.UnitTests.Features.Songs;

public class SongDifficultyResolutionTests
{
    private static readonly SongHash _hash = SongHash.TryCreate(new string('a', 40)).Value;
    private static readonly SSLeaderboardId _leaderboardId = SSLeaderboardId.TryCreate(123).Value;
    private static readonly DateTimeOffset _createdAt = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    private sealed class CheckedHandler(
        ServerDbContext db,
        HttpStatusCode statusCode,
        string body) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            db.Database.CurrentTransaction.Should().BeNull();
            return Task.FromResult(new HttpResponseMessage(statusCode) { Content = new StringContent(body) });
        }
    }

    private sealed class DifficultyReads : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;

            return ValueTask.FromResult(result);
        }
    }

    private sealed class DraftInsertFailure : DbCommandInterceptor
    {
        public int Attempts { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("INSERT INTO \"MapRequestThreads\"", StringComparison.Ordinal)
                || ++Attempts != 1)
                return result;

            await using var failure = command.Connection!.CreateCommand();
            failure.Transaction = command.Transaction;
            failure.CommandText = "DO $$ BEGIN RAISE EXCEPTION 'Retry draft' USING ERRCODE = '40001'; END $$;";
            await failure.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }

    private sealed class ResponseHandler(HttpStatusCode statusCode, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                               CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(statusCode) { Content = new StringContent(body) });
    }

    private sealed class ConnectionTimeoutHandler(bool requestTimeout) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromException<HttpResponseMessage>(requestTimeout
                ? new TaskCanceledException("Request timed out.")
                : new HttpRequestException("Connection timed out."));
    }

    private sealed class TestDatabase(DbContextOptions<ServerDbContext> options) : IAsyncDisposable
    {
        public ServerDbContext Context { get; } = new(options);

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Context.Database.EnsureDeletedAsync();
            }
            finally
            {
                await Context.DisposeAsync();
            }
        }

        public ServerDbContext CreateContext() => new(options);

        public ServerDbContext CreateRetryingContext(DbCommandInterceptor interceptor)
            => new(new DbContextOptionsBuilder<ServerDbContext>(options)
                .UseNpgsql(npgsql => npgsql.EnableRetryOnFailure(2, TimeSpan.Zero, null))
                .AddInterceptors(interceptor)
                .Options);

        public static async Task<TestDatabase> CreateAsync(bool seedDifficulties = true)
        {
            var connectionString = await PostgresTestServer.GetConnectionStringAsync();
            var connection = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = $"guildsaber_song_test_{Guid.NewGuid():N}", Pooling = false
            };
            var optionsBuilder = new DbContextOptionsBuilder<ServerDbContext>()
                .UseNpgsql(connection.ConnectionString)
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
            optionsBuilder.WithExpressionExpanding();
            var database = new TestDatabase(optionsBuilder.Options);
            try
            {
                await database.Context.Database.MigrateAsync();
                database.Context.GameModes.AddRange(
                    new GameMode { Id = new GameMode.GameModeId(1), Name = "Standard" },
                    new GameMode { Id = new GameMode.GameModeId(2), Name = "OneSaber" });
                if (seedDifficulties)
                    database.Context.AddRange(
                        new Song
                        {
                            Id = new Song.SongId(1), Hash = _hash, UploadedAt = _createdAt,
                            Info = new SongInfo("Test", "Test", "", "Artist", "Mapper")
                        },
                        new Song
                        {
                            Id = new Song.SongId(2), Hash = SongHash.TryCreate(new string('b', 40)).Value,
                            UploadedAt = _createdAt,
                            Info = new SongInfo("Other version", "Other version", "", "Artist", "Mapper")
                        },
                        CreateDifficulty(1, 1, 1, EDifficulty.Expert), CreateDifficulty(2, 1, 1, EDifficulty.Hard),
                        CreateDifficulty(3, 1, 2, EDifficulty.Expert), CreateDifficulty(4, 2, 1, EDifficulty.Expert));
                await database.Context.SaveChangesAsync();
                database.Context.ChangeTracker.Clear();
                return database;
            }
            catch
            {
                await database.DisposeAsync();
                throw;
            }
        }
    }

    [Test]
    [UsedImplicitly(Reason = "TUnit invokes this method on a test instance.")]
    public async Task DraftCreation_ShouldResolveRemoteMetadataOnceOutsideRetriedTransactions()
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        await SeedRequestParentsAsync(database.Context);
        var failure = new DraftInsertFailure();
        await using var db = database.CreateRetryingContext(failure);
        var beatMap = CreateBeatMap();
        using var beatSaver = new CheckedHandler(db, HttpStatusCode.OK, JsonSerializer.Serialize(beatMap));
        using var beatLeader = new CheckedHandler(db, HttpStatusCode.OK,
            JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaber = new CheckedHandler(db, HttpStatusCode.NotFound, "");
        using var beatSaverClient = new HttpClient(beatSaver);
        using var beatLeaderClient = new HttpClient(beatLeader);
        using var scoreSaberClient = new HttpClient(scoreSaber);
        beatSaverClient.BaseAddress = new Uri("https://test.invalid");
        beatLeaderClient.BaseAddress = new Uri("https://test.invalid");
        scoreSaberClient.BaseAddress = new Uri("https://test.invalid");
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(beatLeaderClient), new ScoreSaberApi(scoreSaberClient)),
            TimeProvider.System, Options.Create(new MapRequestSettings()));

        (await service.CreateAsync(new ContextId(1), null, new PlayerId(1), CreateDraftRequest(
                new MapProposalRequests.MapVersionInput(new MapProposalRequests.SongReference.ByKey(beatMap.Id),
                    "Standard", EDifficulty.Expert, "Standard", 0))))
            .Should().BeOfType<DraftResponse.Success>();

        failure.Attempts.Should().Be(2);
        beatSaver.Requests.Should().Be(1);
        beatLeader.Requests.Should().Be(1);
        scoreSaber.Requests.Should().Be(1);
        (await db.Songs.CountAsync()).Should().Be(1);
        (await db.SongDifficulties.CountAsync()).Should().Be(1);
        (await db.MapProposals.CountAsync()).Should().Be(1);
        db.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    [Arguments("success")]
    [Arguments("validation")]
    [Arguments("delete_failure")]
    public async Task ReplaceDraft_ShouldPreserveOriginalUntilReplacementCommits(string outcome)
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        var db = database.Context;
        await SeedRequestParentsAsync(db);
        using var beatSaverClient = CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(CreateBeatMap()));
        using var beatLeaderClient =
            CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaberClient = CreateClient(HttpStatusCode.NotFound);
        var settings = Options.Create(new MapRequestSettings { MaxDraftsPerPlayer = 1 });
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(beatLeaderClient), new ScoreSaberApi(scoreSaberClient)),
            TimeProvider.System, settings);
        var request = CreateDraftRequest(new MapProposalRequests.MapVersionInput(
                new MapProposalRequests.SongReference.ByHash(_hash), "Standard", EDifficulty.Expert, "Standard",
                0)) with
            {
                Rating = new RankedMapRequests.ManualRating(1, .5f), Comment = "Original draft"
            };
        var original =
            (await service.CreateAsync(new ContextId(1), null, new PlayerId(1), request))
            .Should().BeOfType<DraftResponse.Success>().Which.Proposal;

        (await service.ReplaceAsync(new ContextId(1), original.ThreadId, original.Id, new PlayerId(2), request))
            .Should().BeOfType<DraftResponse.DraftNotFound>();
        (await service.ReplaceAsync(new ContextId(2), original.ThreadId, original.Id, new PlayerId(1), request))
            .Should().BeOfType<DraftResponse.DraftNotFound>();

        if (outcome == "delete_failure")
            await db.Database.ExecuteSqlRawAsync("""
                                                 CREATE FUNCTION reject_draft_delete() RETURNS trigger LANGUAGE plpgsql AS $$
                                                 BEGIN RAISE EXCEPTION 'Simulated delete failure' USING ERRCODE = '23503'; END $$;
                                                 CREATE TRIGGER reject_draft_delete BEFORE DELETE ON "MapProposals"
                                                 FOR EACH ROW EXECUTE FUNCTION reject_draft_delete();
                                                 """);

        var result = await service.ReplaceAsync(new ContextId(1), original.ThreadId, original.Id, new PlayerId(1),
            request with
            {
                Comment = "Revised draft",
                CategoryIds = outcome == "validation" ? [new CategoryId(999)] : request.CategoryIds
            });

        if (outcome == "success")
        {
            var replacement = result.Should().BeOfType<DraftResponse.Success>().Which.Proposal;
            replacement.Id.Should().NotBe(original.Id);
            replacement.ThreadId.Should().Be(original.ThreadId);
            replacement.Comment.Should().Be("Revised draft");
            (await db.MapProposals.AnyAsync(x => x.Id == original.Id)).Should().BeFalse();
            db.ChangeTracker.Entries().Should().NotContain(x => ReferenceEquals(x.Entity, original));

            var submission =
                new MapProposalService(db, TimeProvider.System, new BeatLeaderApi(beatLeaderClient), settings);
            (await submission.SubmitAsync(new ContextId(1), replacement.Id, new PlayerId(1)))
                .Should().BeOfType<MapProposalService.TransitionResponse.Success>();
            (await service.ReplaceAsync(new ContextId(1), replacement.ThreadId, replacement.Id, new PlayerId(1),
                request)).Should().BeOfType<DraftResponse.DraftNotFound>();
        }
        else
        {
            if (outcome == "validation") result.Should().BeOfType<DraftResponse.ValidationFailure>();
            else result.Should().BeOfType<DraftResponse.Conflict>();
            (await db.MapProposals.Include(x => x.Change).SingleAsync()).Comment.Should().Be("Original draft");
            (await db.MapProposals.Include(x => x.Change).SingleAsync()).Id.Should().Be(original.Id);
        }

        (await db.MapProposals.CountAsync()).Should().Be(1);
        (await db.MapRequestThreads.CountAsync()).Should().Be(1);
        db.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    public async Task CreateDraft_ShouldResolveKeyAndHistoricalHashAndKeepProposalsInTheSameContext()
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        var db = database.Context;
        await SeedRequestParentsAsync(db);
        var historical = CreateBeatMap().Versions[0];
        historical.Hash = SongHash.TryCreate(new string('b', 40)).Value;
        historical.CreatedAt = _createdAt.AddDays(1); // Array order, not date, determines BeatSaver's current version.
        var beatMap = CreateBeatMap();
        beatMap.Versions.Insert(0, historical);
        var lightshow = CreateBeatMap().Versions[0].Diffs[0];
        lightshow.Difficulty = "Easy";
        lightshow.MaxScore = 0;
        beatMap.Versions[^1].Diffs.Add(lightshow);
        using var beatSaverClient = CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(beatMap));
        using var beatLeaderClient =
            CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaberClient = CreateClient(HttpStatusCode.NotFound);
        var lookupService = new MapRequestLookupService(db, new BeatSaverApi(beatSaverClient));
        var lookup = (await lookupService.LookupAsync(new MapProposalRequests.SongReference.ByKey(beatMap.Id),
            CancellationToken.None)).Value!;
        lookup.Song.Hash.Should().Be(_hash);
        lookup.Difficulties.Should().ContainSingle().Which.Difficulty.Should().Be(EDifficulty.Expert);
        (await lookupService.LookupAsync(new MapProposalRequests.SongReference.ByHash(historical.Hash),
            CancellationToken.None)).Value!.Song.Hash.Should().Be(historical.Hash);
        (await db.Songs.CountAsync()).Should().Be(0);
        (await db.MapRequestThreads.CountAsync()).Should().Be(0);
        db.ChangeTracker.HasChanges().Should().BeFalse();
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(beatLeaderClient), new ScoreSaberApi(scoreSaberClient)),
            TimeProvider.System, Options.Create(new MapRequestSettings()));
        var request = CreateDraftRequest(
            new MapProposalRequests.MapVersionInput(new MapProposalRequests.SongReference.ByKey(beatMap.Id), "Standard",
                EDifficulty.Expert, "Standard", 1),
            new MapProposalRequests.MapVersionInput(new MapProposalRequests.SongReference.ByHash(historical.Hash),
                "Standard", EDifficulty.Expert,
                "Standard", 0));

        var draft =
            (await service.CreateAsync(new ContextId(1), null, new PlayerId(1), request))
            .Should().BeOfType<DraftResponse.Success>().Which.Proposal;

        draft.Id.Value.Should().BeGreaterThan(0);
        draft.ThreadId.Value.Should().BeGreaterThan(0);
        ((MapProposalChange.Rank)draft.Change).Rating.AccStar.Should().BeNull();
        ((MapProposalChange.Rank)draft.Change).Rating.DiffStar!.Value.Value.Should().Be(5);
        ((MapProposalChange.Rank)draft.Change).Rating.IsAccStarAutoCalculated.Should().BeFalse();
        ((MapProposalChange.Rank)draft.Change).MapVersions.Should().HaveCount(2).And
            .OnlyContain(x => x.SongDifficultyId.Value > 0);
        ((MapProposalChange.Rank)draft.Change).MapVersions.Single(x => x.Order == 0).PlayModeName.Should()
            .Be("Standard");
        ((MapProposalChange.Rank)draft.Change).Categories.Single().Name.Should().Be("Category");
        ((MapProposalChange.Rank)draft.Change).Achievements.Single().Name.Should().Be("Achievement");
        var hashes = await db.MapProposalVersions.Where(x => x.ProposalId == draft.Id).OrderBy(x => x.Order)
            .Select(x => db.Songs.Single(song => song.Id == x.SongDifficulty.SongId).Hash).ToArrayAsync();
        hashes.Should().Equal(historical.Hash, _hash);

        (await service.CreateAsync(new ContextId(2), draft.ThreadId, new PlayerId(1), request))
            .Should().BeOfType<DraftResponse.ThreadNotFound>();
        (await service.CreateAsync(new ContextId(1), draft.ThreadId, new PlayerId(1), request))
            .Should().BeOfType<DraftResponse.Success>();
        (await db.MapRequestThreads.CountAsync()).Should().Be(1);
        (await db.MapProposals.CountAsync()).Should().Be(2);
        (await db.SongDifficulties.CountAsync()).Should().Be(2);
        (await db.RankedMaps.AnyAsync()).Should().BeFalse();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PlayerRevision_ShouldResolveOnlyTheNewHashAndKeepExactlyTheRequestedVersions(bool useKey)
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        await SeedRequestParentsAsync(db);
        var contextId = new ContextId(1);
        var playerId = new PlayerId(1);
        var updated = SongHash.TryCreate(new string('b', SongHash.ExactLength)).Value;
        var updatedDifficultyId = new SongDifficultyId(4);
        var beatMap = SongTestData.CreateBeatMap(updated, EDifficulty.Expert);
        await db.Songs.Where(x => x.Hash == _hash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.BeatSaverKey, beatMap.Id));
        var map = new RankedMap
        {
            GuildId = new GuildId(1), ContextId = contextId, Info = new RankedMapInfo(_createdAt, _createdAt),
            Thread = new MapRequestThread { ContextId = contextId, AuthorId = playerId, CreatedAt = _createdAt },
            Requirements = new RankedMapRequirements(false, false, null, 0, 0, null),
            Rating = new RankedMapRating
            {
                AccStar = AccuracyStar.TryCreate(1).Value, DiffStar = DifficultyStar.TryCreate(5).Value
            },
            MapVersions =
            [
                new MapVersion
                {
                    SongId = new Song.SongId(1), SongDifficultyId = new SongDifficultyId(1),
                    PlayModeId = new PlayMode.PlayModeId(1), AddedAt = _createdAt
                }
            ]
        };
        db.RankedMaps.Add(map);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // BeatSaver no longer serves the ranked hash. The other difficulty still needs a leaderboard.
        using var beatSaver = new CheckedHandler(db, HttpStatusCode.OK, JsonSerializer.Serialize(beatMap));
        using var beatSaverClient = new HttpClient(beatSaver) { BaseAddress = new Uri("https://test.invalid") };
        using var beatLeaderClient = CreateClient(HttpStatusCode.OK,
            JsonSerializer.Serialize(SongTestData.CreateBeatLeaderResponse(updated, EDifficulty.Expert)));
        using var scoreSaberClient = CreateClient(HttpStatusCode.NotFound);
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(beatLeaderClient), new ScoreSaberApi(scoreSaberClient)),
            TimeProvider.System, Options.Create(new MapRequestSettings()));
        var original = new MapProposalRequests.MapVersionInput(new MapProposalRequests.SongReference.ByHash(_hash),
            "Standard", EDifficulty.Expert, "Standard", 1);
        var primary = original with { Song = new MapProposalRequests.SongReference.ByHash(updated), Order = 0 };
        var latest = useKey ? primary with { Song = new MapProposalRequests.SongReference.ByKey(beatMap.Id) } : primary;

        var draft = (await service.CreateAsync(contextId, map.ThreadId, playerId, CreateDraftRequest(original, latest)))
            .Should().BeOfType<DraftResponse.Success>().Which.Proposal;

        (await db.MapProposalVersions.OrderBy(x => x.Order).Select(x => x.SongDifficultyId).ToArrayAsync())
            .Should().Equal(updatedDifficultyId, new SongDifficultyId(1));
        (await db.SongDifficulties.SingleAsync(x => x.Id == updatedDifficultyId)).BLLeaderboardId.Should().NotBeNull();
        (await db.Songs.SingleAsync(x => x.Hash == updated)).BeatSaverKey.Should().Be(beatMap.Id);
        beatSaver.Requests.Should().Be(1);

        (await service.ReplaceAsync(contextId, map.ThreadId, draft.Id, playerId,
                CreateDraftRequest(primary, primary with { Order = 1 })))
            .Should().BeOfType<DraftResponse.ValidationFailure>();
        (await service.ReplaceAsync(contextId, map.ThreadId, draft.Id, playerId, CreateDraftRequest(primary)))
            .Should().BeOfType<DraftResponse.Success>();
        (await db.MapProposalVersions.SingleAsync()).SongDifficultyId.Should().Be(updatedDifficultyId);
        beatSaver.Requests.Should().Be(1);

        // Only a revision of the original ranking can carry its version without a leaderboard.
        (await service.CreateAsync(contextId, null, playerId, CreateDraftRequest(original)))
            .Should().BeOfType<DraftResponse.ResolutionFailure>();
        beatSaver.Requests.Should().Be(2);
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task FailedDraft_ShouldDiscardImportsOrBackfills(
        bool ambiguousRatingSource, bool existingDifficulty)
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: existingDifficulty);
        var db = database.Context;
        await SeedRequestParentsAsync(db);
        var beatMap = CreateBeatMap();
        var otherHash = SongHash.TryCreate(new string('c', 40)).Value;
        if (ambiguousRatingSource)
        {
            var other = CreateBeatMap().Versions[0];
            other.Hash = otherHash;
            beatMap.Versions.Insert(0, other);
        }

        using var beatSaverClient = CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(beatMap));
        using var beatLeaderClient =
            CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaberClient = CreateClient(HttpStatusCode.NotFound);
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(beatLeaderClient), new ScoreSaberApi(scoreSaberClient)),
            TimeProvider.System, Options.Create(new MapRequestSettings()));
        var request = CreateDraftRequest(
            new MapProposalRequests.MapVersionInput(new MapProposalRequests.SongReference.ByKey(beatMap.Id), "Standard",
                EDifficulty.Expert, "Standard", 0),
            new MapProposalRequests.MapVersionInput(new MapProposalRequests.SongReference.ByHash(otherHash), "Standard",
                EDifficulty.Expert, "Standard",
                0));

        var result =
            await service.CreateAsync(new ContextId(1), null, new PlayerId(1), request);

        if (ambiguousRatingSource) result.Should().BeOfType<DraftResponse.ValidationFailure>();
        else result.Should().BeOfType<DraftResponse.ResolutionFailure>();
        db.ChangeTracker.HasChanges().Should().BeFalse();
        await db.SaveChangesAsync(); // No failed import or backfill may leak into a later save.
        (await db.MapRequestThreads.AnyAsync()).Should().BeFalse();
        (await db.MapProposals.AnyAsync()).Should().BeFalse();
        (await db.Songs.CountAsync()).Should().Be(existingDifficulty ? 2 : 0);
        (await db.SongDifficulties.AnyAsync(x => x.BLLeaderboardId != null)).Should().BeFalse();
    }

    private static MapProposalRequests.CreateDraft.Rank CreateDraftRequest(
        params MapProposalRequests.MapVersionInput[] versions)
        => new(versions, new RankedMapRequests.RankedMapRequirements(),
            new RankedMapRequests.ManualRating(DifficultyStar: 5), [new CategoryId(1)], [new AchievementId(1)]);

    private static async Task SeedRequestParentsAsync(ServerDbContext db)
    {
        db.AddRange(
            new Guild
            {
                Id = new GuildId(1),
                Info = GuildInfo.TryCreate("Test Guild", "TEST", "Test guild", Color.White, _createdAt).Value,
                Requirements = default, Status = Guild.EGuildStatus.Unverified, DiscordInfo = default
            },
            new Context { Id = new ContextId(1), GuildId = new GuildId(1), Info = new ContextInfo("Main", "") },
            new Context { Id = new ContextId(2), GuildId = new GuildId(1), Info = new ContextInfo("Other", "") },
            new Player
            {
                Id = new PlayerId(1), CubeCommunityId = CubeCommunityId.TryParse("player-1").Value,
                Info = new PlayerInfo("Author", "", "", _createdAt), Platform = default,
                LinkedAccounts = default, SubscriptionInfo = default
            },
            new PlayMode { Id = new PlayMode.PlayModeId(1), Name = "Standard" },
            new Category
            {
                Id = new CategoryId(1), GuildId = new GuildId(1), ContextId = new ContextId(1),
                Info = CategoryInfo.TryCreate("Category", "Test category").Value
            },
            new RankedMapListAchievement(new AchievementId(1), new ContextId(1),
                new AchievementInfo("Achievement", Color.White), default, default, 1));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [Test]
    public async Task ScoreSaberPage_ShouldResolveKnownAndMissingLeaderboardsWithTwoReads()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var known = CreatePlayerScore(123);
        var hard = CreatePlayerScore(124, new string('A', 40), "solostandard", EDifficulty.Hard);
        var oneSaber = CreatePlayerScore(125, gameMode: "OneSaber");
        var conflict = CreatePlayerScore(126, new string('b', 40));
        var unmatched = CreatePlayerScore(127, new string('c', 40));
        var ost = CreatePlayerScore(128, "_ostFoo");
        var reads = new DifficultyReads();

        await db.SongDifficulties
            .Where(x => x.Id == new SongDifficultyId(4))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, known.Leaderboard.Id));

        await using var context = database.CreateRetryingContext(reads);
        var resolved = await PlayerScoresPipeline.ResolveSongDifficultyIdsAsync(
            [known, hard, hard, oneSaber, conflict, unmatched, ost], context, CancellationToken.None);

        reads.Count.Should().Be(2);
        resolved.Should().HaveCount(3);
        resolved[known.Leaderboard.Id].Should().Be(new SongDifficultyId(4));
        resolved[hard.Leaderboard.Id].Should().Be(new SongDifficultyId(2));
        resolved[oneSaber.Leaderboard.Id].Should().Be(new SongDifficultyId(3));

        var repeated = await PlayerScoresPipeline.ResolveSongDifficultyIdsAsync(
            [known, hard, oneSaber], context, CancellationToken.None);

        reads.Count.Should().Be(3);
        repeated.Should().BeEquivalentTo(resolved);
    }

    [Test]
    [Arguments("SoloStandard", EDifficulty.Expert, 1)]
    [Arguments("solostandard", EDifficulty.Hard, 2)]
    [Arguments("OneSaber", EDifficulty.Expert, 3)]
    public async Task MissingScoreSaberId_ShouldMatchHashCharacteristicAndDifficulty(
        string gameMode, EDifficulty difficulty, long expectedId)
    {
        await using var database = await TestDatabase.CreateAsync();
        var leaderboard = CreateLeaderboard(_hash.ToString().ToUpperInvariant(), gameMode, difficulty);

        var result = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            leaderboard, database.Context, CancellationToken.None);

        result.HasValue.Should().BeTrue();
        result.Value.Should().Be(new SongDifficultyId(expectedId));
        var resolved = await database.Context.SongDifficulties.Where(x => x.SSLeaderboardId != null).SingleAsync();
        resolved.Id.Should().Be(result.Value);
        resolved.SSLeaderboardId.Should().Be(_leaderboardId);
        database.Context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    public async Task DuplicateScoreSaberMappings_ShouldResolveTheSameDifficultyForLiveAndHistory()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var play = CreatePlayerScore(123);

        await db.SongDifficulties
            .Where(x => x.Id == new SongDifficultyId(4))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, play.Leaderboard.Id));
        await db.SongDifficulties
            .Where(x => x.Id == new SongDifficultyId(1))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, play.Leaderboard.Id));

        var live = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            play.Leaderboard, db, CancellationToken.None);
        var history = await PlayerScoresPipeline.ResolveSongDifficultyIdsAsync(
            [play], db, CancellationToken.None);

        live.Value.Should().Be(new SongDifficultyId(1));
        history[play.Leaderboard.Id].Should().Be(live.Value);
    }

    [Test]
    public async Task KnownScoreSaberId_ShouldUseExistingMapping()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.Context.SongDifficulties.Where(x => x.Id == new SongDifficultyId(1))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, _leaderboardId));

        var result = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            CreateLeaderboard(), database.Context, CancellationToken.None);

        result.Value.Should().Be(new SongDifficultyId(1));
        (await database.Context.SongDifficulties.CountAsync(x => x.SSLeaderboardId != null)).Should().Be(1);
    }

    [Test]
    [Arguments("_ostFoo", "SoloStandard", EDifficulty.Expert)]
    [Arguments("cccccccccccccccccccccccccccccccccccccccc", "SoloStandard", EDifficulty.Expert)]
    [Arguments("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Lawless", EDifficulty.Expert)]
    [Arguments("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "SoloStandard", EDifficulty.Easy)]
    public async Task UnmatchedScore_ShouldNotCreateOrChangeDifficulties(
        string hash, string gameMode, EDifficulty difficulty)
    {
        await using var database = await TestDatabase.CreateAsync();

        var result = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            CreateLeaderboard(hash, gameMode, difficulty), database.Context, CancellationToken.None);

        result.HasValue.Should().BeFalse();
        (await database.Context.SongDifficulties.CountAsync()).Should().Be(4);
        (await database.Context.SongDifficulties.AnyAsync(x => x.SSLeaderboardId != null)).Should().BeFalse();
    }

    [Test]
    public async Task ConflictingScoreSaberId_ShouldNotBeOverwritten()
    {
        await using var database = await TestDatabase.CreateAsync();
        var existingId = SSLeaderboardId.TryCreate(456).Value;
        await database.Context.SongDifficulties.Where(x => x.Id == new SongDifficultyId(1))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, existingId));

        var result = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            CreateLeaderboard(), database.Context, CancellationToken.None);

        result.HasValue.Should().BeFalse();
        (await database.Context.SongDifficulties.SingleAsync(x => x.Id == new SongDifficultyId(1)))
            .SSLeaderboardId.Should().Be(existingId);
    }

    [Test]
    public async Task AmbiguousHashCasing_ShouldNotChooseAnArbitraryDifficulty()
    {
        await using var database = await TestDatabase.CreateAsync();
        database.Context.AddRange(
            new Song
            {
                Id = new Song.SongId(3), Hash = SongHash.TryCreate(_hash.ToString().ToUpperInvariant()).Value,
                UploadedAt = _createdAt, Info = new SongInfo("Duplicate", "Duplicate", "", "Artist", "Mapper")
            },
            CreateDifficulty(5, 3, 1, EDifficulty.Expert));
        await database.Context.SaveChangesAsync();
        database.Context.ChangeTracker.Clear();

        var result = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            CreateLeaderboard(), database.Context, CancellationToken.None);
        var page = await PlayerScoresPipeline.ResolveSongDifficultyIdsAsync(
            [CreatePlayerScore(123)], database.Context, CancellationToken.None);

        result.HasValue.Should().BeFalse();
        page.Should().BeEmpty();
        (await database.Context.SongDifficulties.AnyAsync(x => x.SSLeaderboardId != null)).Should().BeFalse();
    }

    [Test]
    public async Task ConcurrentImports_ShouldResolveTheSameDifficulty()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var firstContext = database.CreateContext();
        await using var secondContext = database.CreateContext();

        var live = PlayerScoresPipeline.ResolveSongDifficultyIdAsync(CreateLeaderboard(), firstContext,
            CancellationToken.None);
        var history = PlayerScoresPipeline.ResolveSongDifficultyIdsAsync([CreatePlayerScore(123)], secondContext,
            CancellationToken.None);

        await Task.WhenAll(live, history);

        (await live).Value.Should().Be(new SongDifficultyId(1));
        (await history)[_leaderboardId].Should().Be(new SongDifficultyId(1));
        (await database.Context.SongDifficulties.CountAsync(x => x.SSLeaderboardId == _leaderboardId)).Should().Be(1);
    }

    [Test]
    public async Task Backfill_ShouldNotSaveUnrelatedTrackedChanges()
    {
        await using var database = await TestDatabase.CreateAsync();
        var gameMode = await database.Context.GameModes.AsTracking().SingleAsync(x => x.Name == "Standard");
        gameMode.Name = "Pending change";

        var result = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            CreateLeaderboard(), database.Context, CancellationToken.None);

        result.Value.Should().Be(new SongDifficultyId(1));
        database.Context.ChangeTracker.HasChanges().Should().BeTrue();
        await using var verificationContext = database.CreateContext();
        (await verificationContext.GameModes.SingleAsync(x => x.Id == gameMode.Id)).Name.Should().Be("Standard");
    }

    [Test]
    public async Task ZeroScoreSelectedDifficulty_ShouldFailWithoutStagingChanges()
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        using var client = CreateClient(HttpStatusCode.NotFound);
        var service = new SongService(database.Context, new BeatLeaderApi(client), new ScoreSaberApi(client));
        var beatMap = CreateBeatMap();
        beatMap.Versions[0].Diffs[0].MaxScore = 0;

        var result = await service.GetOrCreateDifficultyAsync(beatMap, BeatSaverApi.SelectLatestBeatMapVersion,
            await database.Context.GameModes.SingleAsync(x => x.Name == "Standard"), EDifficulty.Expert,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("MaxScore");
        database.Context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    public async Task CreateWithoutScoreSaberLeaderboard_ShouldAllowBackfillFromFirstScore()
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        using var beatLeaderClient =
            CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaberClient = CreateClient(HttpStatusCode.NotFound);
        var service = new SongService(database.Context, new BeatLeaderApi(beatLeaderClient),
            new ScoreSaberApi(scoreSaberClient));
        var gameMode = await database.Context.GameModes.SingleAsync(x => x.Name == "Standard");

        var result = await service.GetOrCreateDifficultyAsync(
            CreateBeatMap(), BeatSaverApi.SelectLatestBeatMapVersion, gameMode, EDifficulty.Expert,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.difficulty.BLLeaderboardId.Should().Be(BLLeaderboardId.TryCreate("test-leaderboard").Value);
        result.Value.difficulty.SSLeaderboardId.Should().BeNull();
        await database.Context.SaveChangesAsync();
        database.Context.ChangeTracker.Clear();

        var resolved = await PlayerScoresPipeline.ResolveSongDifficultyIdAsync(
            CreateLeaderboard(), database.Context, CancellationToken.None);

        resolved.Value.Should().Be(result.Value.difficulty.Id);
        (await database.Context.SongDifficulties.SingleAsync()).SSLeaderboardId.Should().Be(_leaderboardId);
    }

    [Test]
    public async Task TrackedSongWithoutLoadedDifficulties_ShouldReuseExistingDifficulty()
    {
        await using var database = await TestDatabase.CreateAsync();
        var beatLeaderId = BLLeaderboardId.TryCreate("existing-leaderboard").Value;
        await database.Context.SongDifficulties.Where(x => x.Id == new SongDifficultyId(1))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.BLLeaderboardId, beatLeaderId));
        var song = await database.Context.Songs.AsTracking().SingleAsync(x => x.Hash == _hash);
        song.BeatSaverKey = CreateBeatMap().Id;
        await database.Context.SaveChangesAsync();
        database.Context.Entry(song).Collection(x => x.SongDifficulties).IsLoaded.Should().BeFalse();
        using var beatLeaderClient = CreateClient(HttpStatusCode.NotFound);
        using var scoreSaberClient = CreateClient(HttpStatusCode.NotFound);
        var service = new SongService(database.Context, new BeatLeaderApi(beatLeaderClient),
            new ScoreSaberApi(scoreSaberClient));
        var gameMode = await database.Context.GameModes.SingleAsync(x => x.Name == "Standard");

        var result = await service.GetOrCreateDifficultyAsync(
            CreateBeatMap(), BeatSaverApi.SelectLatestBeatMapVersion, gameMode, EDifficulty.Expert,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.song.Should().BeSameAs(song);
        result.Value.difficulty.Id.Should().Be(new SongDifficultyId(1));
        result.Value.difficulty.BLLeaderboardId.Should().Be(beatLeaderId);
        result.Value.difficulty.SSLeaderboardId.Should().BeNull();
        database.Context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound, HttpStatusCode.NotFound, "No BeatLeader leaderboard")]
    [Arguments(HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable, "Failed to retrieve leaderboard info")]
    public async Task MissingBeatLeaderOrScoreSaberFailure_ShouldNotStageANewDifficulty(
        HttpStatusCode beatLeaderStatus, HttpStatusCode scoreSaberStatus, string expectedError)
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        using var beatLeaderClient =
            CreateClient(beatLeaderStatus, JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaberClient = CreateClient(scoreSaberStatus);
        var service = new SongService(database.Context, new BeatLeaderApi(beatLeaderClient),
            new ScoreSaberApi(scoreSaberClient));
        var gameMode = await database.Context.GameModes.SingleAsync(x => x.Name == "Standard");

        var result = await service.GetOrCreateDifficultyAsync(
            CreateBeatMap(), BeatSaverApi.SelectLatestBeatMapVersion, gameMode, EDifficulty.Expert,
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain(expectedError);
        database.Context.ChangeTracker.HasChanges().Should().BeFalse();
        (await database.Context.Songs.AnyAsync()).Should().BeFalse();
        (await database.Context.SongDifficulties.AnyAsync()).Should().BeFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BeatSaverHashLookup_ShouldReportTransportFailures(bool requestTimeout)
    {
        using var client = CreateTimeoutClient(requestTimeout);

        var result = await new BeatSaverApi(client).GetBeatMapAsync(_hash);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeOfType<BeatSaverApi.Error.Other>().Which.Message.Should()
            .Contain($"maps/hash/{_hash}").And.Contain("timed out");
    }

    [Test]
    public async Task BeatSaverHashLookup_ShouldPropagateCallerCancellation()
    {
        using var client = CreateTimeoutClient(requestTimeout: true);
        var api = new BeatSaverApi(client);
        Func<Task> lookup = () => api.GetBeatMapAsync(_hash, new CancellationToken(canceled: true));

        await lookup.Should().ThrowAsync<OperationCanceledException>();
    }

    [Test]
    public async Task BeatSaverLookup_ShouldKeepTheRetryDelayForEachRoute()
    {
        using var client = CreateClient(HttpStatusCode.TooManyRequests);
        var api = new BeatSaverApi(client);

        var byHash = await api.GetBeatMapAsync(_hash);
        var byKey = await api.GetBeatMapAsync(CreateBeatMap().Id);

        byHash.Error.Should().Be(new BeatSaverApi.Error.RateLimitExceeded(TimeSpan.FromMinutes(1)));
        byKey.Error.Should().Be(new BeatSaverApi.Error.RateLimitExceeded(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public async Task ExactHash_ShouldVerifyAMissingKeyAndRejectAConflictingKeyFromCache()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        await SeedRequestParentsAsync(db);
        var contextId = new ContextId(1);
        var beatMap = CreateBeatMap();
        var leaderboardId = BLLeaderboardId.TryCreate("existing-leaderboard").Value;
        await db.SongDifficulties.Where(x => x.Id == new SongDifficultyId(1))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.BLLeaderboardId, leaderboardId));

        using var beatSaver = new CheckedHandler(db, HttpStatusCode.OK, JsonSerializer.Serialize(beatMap));
        using var beatSaverClient = new HttpClient(beatSaver) { BaseAddress = new Uri("https://test.invalid") };
        using var client = CreateClient(HttpStatusCode.NotFound);
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(client), new ScoreSaberApi(client)),
            TimeProvider.System, Options.Create(new MapRequestSettings()));

        var song = new MapProposalRequests.SongReference.ByHash(_hash) { ExpectedKey = beatMap.Id };
        var version = new MapProposalRequests.MapVersionInput(song, "Standard", EDifficulty.Expert, "Standard", 0);
        (await service.CreateImportedAsync(contextId, null, CreateDraftRequest(version), CancellationToken.None))
            .Should().BeOfType<DraftResponse.Success>();
        (await db.Songs.SingleAsync(x => x.Hash == _hash)).BeatSaverKey.Should().Be(beatMap.Id);

        var wrongMap = version with { Song = song with { ExpectedKey = BeatSaverKey.TryCreate("fff").Value } };
        (await service.CreateImportedAsync(contextId, null, CreateDraftRequest(wrongMap), CancellationToken.None))
            .Should().BeOfType<DraftResponse.ResolutionFailure>();
        beatSaver.Requests.Should().Be(1);
        (await db.MapProposals.CountAsync()).Should().Be(1);
    }

    [Test]
    [Arguments("BeatLeader")]
    [Arguments("ScoreSaber")]
    public async Task ImportedDraft_ShouldReportLeaderboardTimeoutAsResolutionFailure(string provider)
    {
        await using var database = await TestDatabase.CreateAsync(seedDifficulties: false);
        var db = database.Context;
        await SeedRequestParentsAsync(db);
        var beatMap = CreateBeatMap();
        using var beatSaverClient = CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(beatMap));
        using var beatLeaderClient = provider == "BeatLeader"
            ? CreateTimeoutClient()
            : CreateClient(HttpStatusCode.OK, JsonSerializer.Serialize(CreateBeatLeaderResponse()));
        using var scoreSaberClient = provider == "ScoreSaber"
            ? CreateTimeoutClient()
            : CreateClient(HttpStatusCode.NotFound);
        var service = new MapProposalDraftService(db, new BeatSaverApi(beatSaverClient),
            new SongService(db, new BeatLeaderApi(beatLeaderClient), new ScoreSaberApi(scoreSaberClient)),
            TimeProvider.System, Options.Create(new MapRequestSettings()));

        var request = CreateDraftRequest(new MapProposalRequests.MapVersionInput(
            new MapProposalRequests.SongReference.ByHash(_hash), "Standard", EDifficulty.Expert, "Standard", 0));
        var result = await service.CreateImportedAsync(new ContextId(1), null, request, CancellationToken.None);

        result.Should().BeOfType<DraftResponse.ResolutionFailure>().Which.Message.Should()
            .Contain(provider).And.Contain("Connection timed out");
        (await db.MapProposals.AnyAsync()).Should().BeFalse();
        db.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AddRankedMap_ShouldFinishWhenScoreSaberLeaderboardPageFails(bool transportFailure)
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var matchingDifficulty = db.SongDifficulties.Where(x => x.Id == new SongDifficultyId(1));
        await matchingDifficulty.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId,
            _leaderboardId));
        var difficulty = await matchingDifficulty.SingleAsync();
        using var beatLeaderClient = CreateClient(HttpStatusCode.NotFound);
        using var scoreSaberClient = transportFailure
            ? CreateTimeoutClient()
            : CreateClient(HttpStatusCode.ServiceUnavailable);
        // No scores are returned or stored in this scenario, so score processing dependencies are unused.
        var pipeline = new AddRankedMapPipeline(db, null!, null!, new BeatLeaderApi(beatLeaderClient),
            new ScoreSaberApi(scoreSaberClient), null!, null!, NullLogger<AddRankedMapPipeline>.Instance);

        await pipeline.ExecuteAsync(difficulty, CancellationToken.None);
    }

    private static PlayerScore CreatePlayerScore(
        int id, string? hash = null, string gameMode = "SoloStandard", EDifficulty difficulty = EDifficulty.Expert)
    {
        var player = new ScoreSaberPlayer(ScoreSaberId.TryCreate(SteamId.MinValue).Value, "Player", "Player",
            "FR", null, "", 0, 0);
        var score = new Score(1, 0, _createdAt, null, true, false, ScoreSaberScoreId.TryCreate(id).Value,
            null, 1, 0, 115, [], true, player, PlayOutcome.Clear, null, 0, 1, 115, null, 0);
        var leaderboard = CreateLeaderboard(hash, gameMode, difficulty);
        var leaderboardId = SSLeaderboardId.TryCreate(id).Value;

        return new PlayerScore(score,
            leaderboard with { Id = leaderboardId, Difficulty = leaderboard.Difficulty with { Id = leaderboardId } });
    }

    private static Leaderboard CreateLeaderboard(
        string? hash = null, string gameMode = "SoloStandard", EDifficulty difficulty = EDifficulty.Expert)
        => new(_createdAt, 1,
            new Difficulty(_leaderboardId, difficulty, SSGameMode.TryCreate(gameMode).Value,
                $"_{difficulty}_{gameMode}"),
            _leaderboardId, new Map(1, hash ?? _hash, null, "Test", "", "Artist", "Mapper", 120, "", false),
            115, new Realm(0, "Default", LeaderboardStatus.Unranked, false, 0, null, null, null), 1);

    private static SongDifficulty CreateDifficulty(long id, int songId, int gameModeId, EDifficulty difficulty) => new()
    {
        Id = new SongDifficultyId(id), SongId = new Song.SongId(songId),
        GameModeId = new GameMode.GameModeId(gameModeId), Difficulty = difficulty,
        Stats = new SongDifficultyStats(MaxScore.CreateUnsafe(115).Value, NJS.CreateUnsafe(10).Value, 1, 0, 0, 1, 1)
    };

    private static BeatMap CreateBeatMap() => SongTestData.CreateBeatMap(_hash, EDifficulty.Expert);

    private static BLResponses.LeaderboardsResponse CreateBeatLeaderResponse()
        => SongTestData.CreateBeatLeaderResponse(_hash, EDifficulty.Expert);

    private static HttpClient CreateClient(HttpStatusCode statusCode, string body = "")
        => new(new ResponseHandler(statusCode, body)) { BaseAddress = new Uri("https://leaderboard.test/") };

    private static HttpClient CreateTimeoutClient(bool requestTimeout = false)
        => new(new ConnectionTimeoutHandler(requestTimeout)) { BaseAddress = new Uri("https://leaderboard.test/") };
}