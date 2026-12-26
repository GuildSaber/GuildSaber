extern alias Client;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.Runtime;
using Amazon.S3;
using AwesomeAssertions;
using Client::GuildSaber.Api.Shared;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.CustomApiKey;
using GuildSaber.Api.Features.Auth.CustomApiKey.Interfaces;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Features.Guilds;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.GuildStats.Http;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Api.Features.Guilds.Points.Http;
using GuildSaber.Api.Features.MapRequests;
using GuildSaber.Api.Features.MapRequests.Http;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Api.Features.Players.Notifications.Http;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Songs;
using GuildSaber.Api.Queuing;
using GuildSaber.Api.Setup;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatSaver;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Settings;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ClientRequests = Client::GuildSaber.Api.Features.MapRequests.Http.MapProposalRequests;
using ClientResponses = Client::GuildSaber.Api.Features.MapRequests.Http.MapRequestResponses;
using ClientCategoryRequests = Client::GuildSaber.Api.Features.Guilds.Contexts.Categories.Http.CategoryRequests;
using ClientAchievementRequests = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using ClientAchievementResponses = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;
using ClientPlaylistRequests = Client::GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistRequests;
using GuildSaberClient = Client::GuildSaber.CSharpClient.GuildSaberClient;
using RankedMapRequests = Client::GuildSaber.Api.Features.RankedMaps.Http.RankedMapRequests;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private sealed class RequestTestAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            => Task.FromResult(Request.Headers["X-Test-Player"].FirstOrDefault() is { } id
                ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(AuthConstants.PlayerIdClaimType, id)], Scheme.Name)), Scheme.Name))
                : AuthenticateResult.NoResult());
    }

    [Test]
    public void RankDraft_ShouldSerializeAchievementIdsAsNumbersAndReadQuotedIds()
    {
        var achievementId = new AchievementId(1);
        ClientRequests.CreateDraft request = new ClientRequests.CreateDraft.Rank([],
            new RankedMapRequests.RankedMapRequirements(), new RankedMapRequests.ManualRating(), [], [achievementId]);
        var body = JsonSerializer.SerializeToNode(request, JsonSerializerOptions.Web)!.AsObject();

        body["achievementIds"]![0]!.GetValue<int>().Should().Be(achievementId.Value);
        body.Deserialize<MapProposalRequests.CreateDraft>(JsonSerializerOptions.Web).Should()
            .BeOfType<MapProposalRequests.CreateDraft.Rank>().Which.AchievementIds.Should().Equal(achievementId);

        body["achievementIds"] = new JsonArray(achievementId.ToString());
        body.Deserialize<MapProposalRequests.CreateDraft>(JsonSerializerOptions.Web).Should()
            .BeOfType<MapProposalRequests.CreateDraft.Rank>().Which.AchievementIds.Should().Equal(achievementId);
    }

    private async Task RunApiAsync(
        TestDatabase database, Func<GuildSaberClient, RecordingQueue, Task> run, bool manager = false,
        int mapLimit = 2, AmazonS3Client? storage = null, BeatLeaderApi? beatLeader = null,
        IHeavyBackgroundTaskQueue? heavyQueue = null, HttpMessageHandler? coverCdn = null)
    {
        await database.Context.Players.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsManager, manager));
        if (!manager)
            database.Context.Members.Add(new Member
            {
                GuildId = new GuildId(1), PlayerId = new PlayerId(1), CreatedAt = _createdAt, EditedAt = _createdAt,
                Permissions = Member.EPermission.GuildLeader, JoinState = Member.EJoinState.Joined, Priority = 0
            });
        database.Context.Players.Add(new Player
        {
            Id = new PlayerId(2), CubeCommunityId = CubeCommunityId.TryParse("player-2").Value,
            Info = new PlayerInfo("Community member", "", "", _createdAt),
            Platform = default, LinkedAccounts = new PlayerLinkedAccounts { DiscordId = DiscordId.TryCreate(2).Value },
            SubscriptionInfo = default
        });
        await database.Context.SaveChangesAsync();
        await database.Context.Database.ExecuteSqlRawAsync("""
                                                           SELECT setval(pg_get_serial_sequence('"Categories"', 'Id'), (SELECT MAX("Id") FROM "Categories"));
                                                           SELECT setval(pg_get_serial_sequence('"Achievements"', 'Id'), (SELECT MAX("Id") FROM "Achievements"));
                                                           SELECT setval(pg_get_serial_sequence('"MapRequestThreads"', 'Id'), (SELECT MAX("Id") FROM "MapRequestThreads"));
                                                           """);
        var queue = new RecordingQueue();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.AddApiDefaults();
        builder.Services.AddAuthentication(SessionCookieDefaults.AuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, RequestTestAuthentication>(
                SessionCookieDefaults.AuthenticationScheme, _ => { })
            .AddScheme<AuthenticationSchemeOptions, CustomApiKeyAuthenticationHandler>(
                BasicAuthenticationDefaults.AuthenticationScheme, _ => { });
        builder.Services.AddSingleton(Options.Create(new ApiKeyAuthSettings { Key = "test-key" }));
        builder.Services.AddScoped<ICustomApiKeyAuthenticationService, CustomApiKeyAuthenticationService>();
        builder.Services.AddAuthorizationBuilder()
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .AddAuthenticationSchemes(SessionCookieDefaults.AuthenticationScheme,
                    BasicAuthenticationDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().Build())
            .AddGuildAuthorizationPolicies().AddManagerAuthorizationPolicy().AddOptionalAuthenticationPolicy();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddHybridCache();
        builder.Services.AddSingleton<IAuthorizationHandler, GuildPermissionHandler>();
        builder.Services.AddTransient<IClaimsTransformation, GuildPermissionClaimTransformer>();
        builder.Services.AddScoped<ServerDbContext>(_ => database.CreateContext());
        builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
        builder.Services.AddSingleton(heavyQueue ?? new HeavyBackgroundTaskQueue(16));
        builder.Services.AddGuildsFeature();
        builder.Services.AddGuildMembersFeature();
        builder.Services.AddPointCurvesFeature();
        builder.Services.AddTransient<ScoreAddOrUpdatePipeline>();
        builder.Services.AddSingleton<PlatformPlayerLookup>();
        builder.Services.AddScoped<PlayerDeletionPipeline>();
        builder.Services.AddSingleton(Options.Create(new GuildSettings
        {
            Creation = new GuildCreationSettings { MaxGuildCountPerUser = 1 }
        }));
        builder.Services.AddSingleton(Options.Create(new GuildContextSettings { RequiredBoostPoints = 3 }));
        builder.Services.AddHttpClient();
        if (coverCdn is not null)
            builder.Services.AddHttpClient(Options.DefaultName).ConfigurePrimaryHttpMessageHandler(() => coverCdn);

        var unusedUri = new Uri("http://127.0.0.1:1/");
        builder.Services.AddSingleton(_ => storage ?? new AmazonS3Client(new AnonymousAWSCredentials(),
            new AmazonS3Config { ServiceURL = unusedUri.AbsoluteUri }));
        builder.Services.AddSingleton(Options.Create(new S3Settings
        {
            Endpoint = unusedUri, BucketName = "test", AccessKeyId = "", SecretAccessKey = ""
        }));
        builder.Services.AddSingleton(Options.Create(new LinkSettings
        {
            ApiBaseUri = unusedUri, WebsiteBaseUri = unusedUri, CdnBaseUri = unusedUri
        }));
        builder.Services.AddSingleton<TimeProvider>(new FixedTimeProvider());
        builder.Services.AddSingleton(beatLeader ?? new BeatLeaderApi(_unusedHttpClient));
        builder.Services.AddSingleton(new BeatSaverApi(_unusedHttpClient));
        builder.Services.AddSingleton(new ScoreSaberApi(_unusedHttpClient));
        builder.Services.AddScoped<SongService>();
        builder.Services.AddMapRequestsFeature();
        builder.Services.AddScoped<RankedMapLimitService>();
        builder.Services.AddSingleton(Options.Create(new RankedMapSettings
        {
            DefaultSettings = new RankedMapDefaultSettings { MaxRankedMapCount = mapLimit },
            BoostSettings = new RankedMapBoostSettings()
        }));
        await using var app = builder.Build();
        app.UseExceptionHandler().UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();
        GuildEndpoints.MapEndpoints(app);
        GuildStatsEndpoints.MapEndpoints(app);
        PointEndpoints.MapEndpoints(app);
        PointCurveEndpoints.MapEndpoints(app);
        MemberEndpoints.MapEndpoints(app);
        PlayerEndpoints.MapEndpoints(app);
        NotificationEndpoints.MapEndpoints(app);
        MapRequestEndpoints.MapEndpoints(app);
        RankedMapEndpoints.MapEndpoints(app);
        CategoryEndpoints.MapEndpoints(app);
        AchievementEndpoints.MapEndpoints(app);
        AchievementLineEndpoints.MapEndpoints(app);
        AchievementProfileEndpoints.MapEndpoints(app);
        AchievementStatEndpoints.MapEndpoints(app);
        PlaylistEndpoints.MapEndpoints(app);
        await app.StartAsync();
        try
        {
            var uri = new Uri(app.Urls.Single());
            using var client = new GuildSaberClient(uri, uri, null);
            await run(client, queue);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Test]
    public async Task GetRankedMaps_ShouldKeepSearchTextSeparateFromFiltersAndPagination()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, _) =>
        {
            var player = new PlayerId(1);
            AsPlayer(client.HttpClient, player);
            await AcceptSourceAsync(client, new MapProposalId(1));
            var maps = client.RankedMaps;
            var options = new PaginatedRequestOptions<RankedMapRequests.ERankedMapSorter>(PageSize: 1);
            var filters = new RankedMapRequests.Filters(Search: "Test&page=2 #1+", CategoryIds: [1, 2]);
            var page = (await maps.GetAsync(_source, filters, options)).Value;
            page.Page.Should().Be(1);
            page.PageSize.Should().Be(1);
            page.TotalCount.Should().Be(0);
            (await maps.GetWithScoresAsync(_source, player, filters, options)).Value.TotalCount.Should().Be(0);
            (await maps.GetWithScoresAtMeAsync(_source, filters, options)).Value.TotalCount.Should().Be(0);
            (await maps.GetAsync(_source, filters with { Search = "Test" }, options)).Value.TotalCount.Should().Be(1);
        });
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task HttpClientWorkflow_ShouldPublishVoteBoostAcceptAndExposeHistory(bool manager)
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, queue) =>
        {
            var api = client.MapRequests;
            var matchFilters = new ClientRequests.MatchFilters(SongHash.CreateUnsafe(new string('a', 40)).Value,
                "Standard", EDifficulty.ExpertPlus);
            (await api.GetMatchesAsync(new ContextId(1), matchFilters,
                new PaginatedRequestOptions<ClientRequests.EMapThreadSorter>())).Value.TotalCount.Should().Be(0);
            (await api.LookupSongAsync(new ContextId(1),
                new ClientRequests.SongReference.ByHash(matchFilters.Hash))).Error.Status.Should().Be(401);
            var hidden = await api.GetThreadAsync(new ContextId(1), new MapRequestThreadId(1));
            hidden.IsSuccess.Should().BeTrue();
            hidden.Value.Should().BeNull();
            (await api.SubmitAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1))).Error.Status
                .Should().Be(401);
            client.HttpClient.DefaultRequestHeaders.Add("X-Test-Player", "1");
            var originalCategory = (await client.Categories.GetAllByContextIdAsync(new ContextId(1))).Value.Single();
            (await client.Categories.GetAllByContextIdAsync(new ContextId(2))).Value.Should().BeEmpty();
            var otherCategory = (await client.Categories.CreateAsync(new ContextId(2),
                new ClientCategoryRequests.CreateCategory(originalCategory.Info.Name, "Other context category"))).Value;
            otherCategory.ContextId.Should().Be(new ContextId(2));
            otherCategory.Id.Should().NotBe(originalCategory.Id);
            (await client.Categories.UpdateAsync(new ContextId(1), otherCategory.Id,
                new ClientCategoryRequests.UpdateCategory("Wrong context", "Unchanged"))).IsFailure.Should().BeTrue();
            (await client.Categories.GetAllByContextIdAsync(new ContextId(1))).Value.Should().ContainSingle()
                .Which.Should().Be(originalCategory);

            (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(),
                new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>(Page: 0))).Error.Status.Should().Be(400);
            var mine = await api.GetMineAsync(new ContextId(1), new ClientRequests.Filters(),
                new PaginatedRequestOptions<ClientRequests.EMapProposalSorter>());
            mine.IsSuccess.Should().BeTrue();
            mine.Value.Data.Should().ContainSingle().Which.Should().BeOfType<ClientResponses.Proposal.Draft>();
            client.HttpClient.DefaultRequestHeaders.Remove("X-Test-Player");
            client.HttpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes("1:test-key")));
            (await api.GetMatchesAsync(new ContextId(1), matchFilters,
                    new PaginatedRequestOptions<ClientRequests.EMapThreadSorter>())).Value.Data.Should()
                .ContainSingle().Which.Should().BeOfType<ClientResponses.ThreadMatch.Draft>();
            (await client.HttpClient.GetAsync(
                    "contexts/1/map-requests/matches?hash=invalid&characteristic=Standard&difficulty=ExpertPlus"))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await api.GetThreadAsync(new ContextId(1), new MapRequestThreadId(1))).Value!.Proposals.Should()
                .ContainSingle();
            (await api.GetProposalAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1))).Value
                .Should().BeOfType<ClientResponses.Proposal.Draft>().Which.Change.Should()
                .BeOfType<ClientResponses.ProposalChange.Rank>().Which.Definition.Achievements.Should().ContainSingle()
                .Which.Id.Should().Be(new AchievementId(1));
            (await api.GetMineAsync(new ContextId(1), new ClientRequests.Filters(),
                new PaginatedRequestOptions<ClientRequests.EMapProposalSorter>())).Value.Data.Should().ContainSingle();
            client.HttpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes("2:test-key")));
            (await api.GetThreadAsync(new ContextId(1), new MapRequestThreadId(1))).Value.Should().BeNull();
            (await api.GetProposalAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1))).Value
                .Should().BeNull();
            client.HttpClient.DefaultRequestHeaders.Authorization = null;
            client.HttpClient.DefaultRequestHeaders.Add("X-Test-Player", "1");
            var submitted = await api.SubmitAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1));
            submitted.IsSuccess.Should().BeTrue();
            submitted.Value.Should().BeOfType<ClientResponses.Proposal.Submitted>();
            client.HttpClient.DefaultRequestHeaders.Remove("X-Test-Player");
            client.HttpClient.DefaultRequestHeaders.Add("X-Test-Player", "2");
            (await api.VoteCommunityAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1),
                    new ClientRequests.CommunityVote(true)))
                .IsSuccess.Should().BeTrue();
            (await api.VoteRankingTeamAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1),
                    new ClientRequests.RankingTeamVote(true, null)))
                .Error.Status.Should().Be(403);
            (await api.RemoveRankingTeamVoteAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1)))
                .Error.Status.Should().Be(403);
            (await api.AcceptAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1))).Error.Status
                .Should().Be(403);
            (await api.DenyAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1))).Error.Status
                .Should().Be(403);
            (await api.RemoveCommunityVoteAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1)))
                .IsSuccess.Should().BeTrue();
            client.HttpClient.DefaultRequestHeaders.Remove("X-Test-Player");
            client.HttpClient.DefaultRequestHeaders.Add("X-Test-Player", "1");
            using var missingVoteValue = await client.HttpClient.PutAsync(
                "contexts/1/map-requests/1/proposals/1/votes/community/@me",
                new StringContent("{}", Encoding.UTF8, "application/json"));
            missingVoteValue.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await api.VoteRankingTeamAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1),
                    new ClientRequests.RankingTeamVote(true, "Reviewed")))
                .IsSuccess.Should().BeTrue();
            (await api.VoteCommunityAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1),
                    new ClientRequests.CommunityVote(true)))
                .IsSuccess.Should().BeTrue();
            (await api.RemoveCommunityVoteAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1)))
                .IsSuccess.Should().BeTrue();
            (await api.BoostAsync(new ContextId(1), new MapRequestThreadId(1))).IsSuccess.Should().BeTrue();
            (await api.GetBoostsAsync()).Value.Allocations.Should().ContainSingle();
            client.HttpClient.DefaultRequestHeaders.Remove("X-Test-Player");
            client.HttpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes("1:test-key")));
            var boosted =
                (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(),
                    new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>())).Value.Data.Should()
                .ContainSingle().Which;
            boosted.BoostCount.Should().Be(1);
            boosted.IsBoostedByMe.Should().BeTrue();
            (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(IsRevision: true),
                new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>())).Value.Data.Should().BeEmpty();
            (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(IsRevision: false),
                new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>())).Value.Data.Should().ContainSingle();
            (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(Search: "nonexistent & song"),
                new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>())).Value.Data.Should().BeEmpty();
            await foreach (var page in api.GetQueueAsyncEnumerable(new ContextId(1), new ClientRequests.Filters(),
                               new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>(MaxPage: 1)))
                page.Value.Should().ContainSingle();
            client.HttpClient.DefaultRequestHeaders.Authorization = null;
            (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(),
                    new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>())).Value.Data.Single().IsBoostedByMe
                .Should().BeFalse();
            client.HttpClient.DefaultRequestHeaders.Add("X-Test-Player", "1");

            var accepted = await api.AcceptAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1));
            accepted.IsSuccess.Should().BeTrue();
            accepted.Value.Proposal.Votes.Should().ContainSingle().Which.Should()
                .BeOfType<ClientResponses.Vote.RankingTeam>();
            (await api.GetBoostsAsync()).Value.Allocations.Should().BeEmpty();
            (await api.GetQueueAsync(new ContextId(1), new ClientRequests.Filters(),
                new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>())).Value.Data.Should().BeEmpty();
            (await api.GetThreadAsync(new ContextId(1), new MapRequestThreadId(1))).Value!.RankedMapId.Should()
                .Be(((ClientResponses.Acceptance.Ranked)accepted.Value).RankedMapId);
            (await client.RankedMaps.GetByIdAsync(((ClientResponses.Acceptance.Ranked)accepted.Value).RankedMapId))
                .Value!.ThreadId.Should()
                .Be(new MapRequestThreadId(1));
            (await api.AcceptAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1))).Error.Code
                .Should().Be("invalid_state");
            (await api.RemoveRankingTeamVoteAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1)))
                .Error.Code.Should().Be("invalid_state");

            var db = database.Context;
            db.MapRequestThreads.Add(new MapRequestThread
            {
                Id = new MapRequestThreadId(2), ContextId = new ContextId(1), AuthorId = new PlayerId(1),
                CreatedAt = _createdAt
            });
            var alternative = CreateDraft(1000);
            db.MapProposals.Add(alternative);
            db.Entry(alternative).Property(x => x.ThreadId).CurrentValue = new MapRequestThreadId(2);
            await db.SaveChangesAsync();
            (await api.SubmitAsync(new ContextId(1), new MapRequestThreadId(1), new MapProposalId(1000))).Error.Status
                .Should().Be(404);
            var duplicate = await api.SubmitAsync(new ContextId(1), new MapRequestThreadId(2), new MapProposalId(1000));
            duplicate.Error.Code.Should().Be("duplicate_maps");
            duplicate.Error.Duplicates.Should().ContainSingle().Which.RankedMapId.Should()
                .Be(((ClientResponses.Acceptance.Ranked)accepted.Value).RankedMapId);
            (await api.SubmitAsync(new ContextId(1), new MapRequestThreadId(2), new MapProposalId(1000), force: true))
                .IsSuccess.Should().BeTrue();
            (await api.CloseAsync(new ContextId(1), new MapRequestThreadId(2), new MapProposalId(1000),
                    "Changed my mind"))
                .Value.Should()
                .BeOfType<ClientResponses.Proposal.Closed>();
            using var removedEndpoint = await client.HttpClient.PostAsync("contexts/1/ranked-maps", null);
            removedEndpoint.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
            queue.Count.Should().Be(1);

            var removal = await api.CreateProposalAsync(new ContextId(1), new MapRequestThreadId(1),
                new ClientRequests.CreateDraft.Unrank("The map should be removed."));
            removal.IsSuccess.Should().BeTrue();
            removal.Value.Change.Should().BeOfType<ClientResponses.ProposalChange.Unrank>()
                .Which.TargetAcceptedProposalId.Should().Be(new MapProposalId(1));
            ((ClientResponses.ProposalChange.Unrank)removal.Value.Change).Reason.Should()
                .Be("The map should be removed.");
            (await api.SubmitAsync(new ContextId(1), new MapRequestThreadId(1), removal.Value.Id))
                .IsSuccess.Should().BeTrue();
            (await api.VoteCommunityAsync(new ContextId(1), new MapRequestThreadId(1), removal.Value.Id,
                    new ClientRequests.CommunityVote(true)))
                .IsSuccess.Should().BeTrue();
            (await api.BoostAsync(new ContextId(1), new MapRequestThreadId(1))).IsSuccess.Should().BeTrue();
            var removalQueue = await api.GetQueueAsync(new ContextId(1),
                new ClientRequests.Filters(Search: new string('a', 40)),
                new PaginatedRequestOptions<ClientRequests.EMapRequestSorter>());
            removalQueue.IsSuccess.Should().BeTrue();
            removalQueue.Value.Data.Should().ContainSingle().Which.Proposals.Should().ContainSingle()
                .Which.Should().BeOfType<ClientResponses.ProposalMetadata.Unrank>();
            removalQueue.Value.Data[0].MapVersions.Should().ContainSingle();

            var unranked = await api.AcceptAsync(new ContextId(1), new MapRequestThreadId(1), removal.Value.Id);
            unranked.IsSuccess.Should().BeTrue();
            unranked.Value.Should().BeOfType<ClientResponses.Acceptance.Unranked>().Which.RemovedRankedMapId
                .Should().Be(((ClientResponses.Acceptance.Ranked)accepted.Value).RankedMapId);
            var afterRemoval = (await api.GetThreadAsync(new ContextId(1), new MapRequestThreadId(1))).Value!;
            afterRemoval.RankedMapId.Should().BeNull();
            afterRemoval.Proposals.OfType<ClientResponses.Proposal.Accepted>().Should().HaveCount(2);
            afterRemoval.Proposals.Single(x => x.Id == removal.Value.Id).Votes.Should().ContainSingle();
            (await api.GetBoostsAsync()).Value.Allocations.Should().BeEmpty();
            (await client.RankedMaps.GetByIdAsync(((ClientResponses.Acceptance.Ranked)accepted.Value).RankedMapId))
                .Value.Should().BeNull();
            (await api.CreateProposalAsync(new ContextId(1), new MapRequestThreadId(1),
                    new ClientRequests.CreateDraft.Unrank("Another removal"))).Error.Code
                .Should().Be("unranking_target_changed");
            queue.Count.Should().Be(2);
            await VerifyPrerequisiteDeletionAsync(client, otherCategory.Id, queue);
        }, manager, mapLimit: 1);
    }

    private static async Task VerifyPrerequisiteDeletionAsync(
        GuildSaberClient client, CategoryId categoryId, RecordingQueue queue)
    {
        var contextId = new ContextId(2);
        using var lateDiscriminator = new StringContent(
            """{"info":{"name":"Late discriminator","color":0},"requirement":{"requiredXp":10,"type":"XpThreshold"}}""",
            Encoding.UTF8, "application/json");
        using var created = await client.HttpClient.PostAsync($"contexts/{contextId}/achievements", lateDiscriminator);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var editedAchievement = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        editedAchievement.RootElement.EnumerateObject().Take(3).Select(x => x.Name)
            .Should().Equal("id", "contextId", "info");
        editedAchievement.RootElement.GetProperty("info").GetProperty("name").GetString()
            .Should().Be("Late discriminator");
        editedAchievement.RootElement.TryGetProperty("definition", out _).Should().BeFalse();

        using var missingDiscriminator = new StringContent(
            """{"info":{"name":"Missing discriminator","color":0},"requirement":{"requiredXp":10}}""",
            Encoding.UTF8, "application/json");
        using var invalid =
            await client.HttpClient.PostAsync($"contexts/{contextId}/achievements", missingDiscriminator);
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await invalid.Content.ReadAsStringAsync()).Should().Contain("\"errors\"");

        using var incompleteBindings = new StringContent(
            """{"info":{"name":"Missing Discord role","color":0},"requirement":{"type":"Milestone"},"discordBindings":{}}""",
            Encoding.UTF8, "application/json");
        using var invalidBindings =
            await client.HttpClient.PostAsync($"contexts/{contextId}/achievements", incompleteBindings);
        invalidBindings.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var unknownLine = new StringContent("""{"name":"Missing","achievementIds":[999]}""",
            Encoding.UTF8, "application/json");
        using var missing =
            await client.HttpClient.PutAsync($"contexts/{contextId}/achievement-lines/999", unknownLine);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var poolCategory = (await client.Categories.CreateAsync(contextId,
            new ClientCategoryRequests.CreateCategory("Pool tag", "Category without its own achievements"))).Value;
        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Post, $"contexts/{contextId}/categories"),
                     (HttpMethod.Put, $"contexts/{contextId}/categories/{poolCategory.Id}")
                 })
        {
            using var invalidCategory = new HttpRequestMessage(method, path)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { name = " X ", description = new string('x', 257) }),
                    Encoding.UTF8, "application/json")
            };
            using var response = await client.HttpClient.SendAsync(invalidCategory);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            problem.RootElement.GetProperty("errors").EnumerateObject().Select(x => x.Name)
                .Should().BeEquivalentTo("name", "description");
        }

        var discordRoleId = DiscordRoleId.TryCreate(123456789012345678UL).Value;
        var wallDefinition = new ClientAchievementRequests.SaveAchievement(
            new ClientAchievementRequests.AchievementInfo("Wall", 0),
            new ClientAchievementRequests.Requirement.XpThreshold(default, categoryId),
            new ClientAchievementRequests.DiscordBindings(discordRoleId));
        var wall = (await client.Achievements.CreateAsync(contextId, wallDefinition)).Value!;
        wall.DiscordBindings.Should().Be(wallDefinition.DiscordBindings);
        var wallView = (await client.Achievements.GetViewAsync(wall.Id)).Value!;
        wallView.Info.Should().Be(wall.Info);
        wallView.DiscordBindings.Should().Be(wall.DiscordBindings);
        (await client.Playlists.GetByAchievementIdAsync(wall.Id, ClientPlaylistRequests.PlaylistFilter.None, null))
            .Value.Should().BeNull();
        var milestone = new ClientAchievementRequests.SaveAchievement(
            new ClientAchievementRequests.AchievementInfo("Finish the wall", 0),
            new ClientAchievementRequests.Requirement.Milestone(),
            PrerequisiteGroups: [new ClientAchievementRequests.PrerequisiteGroup(1, [wall.Id])]);
        var next = (await client.Achievements.CreateAsync(contextId, milestone)).Value!;
        var updatedNext = (await client.Achievements.UpdateAsync(contextId, next.Id,
            (next with { Info = next.Info with { Color = 1 } }).ToSaveRequest())).Value!;
        updatedNext.Info.Color.Should().Be(1);
        updatedNext.PrerequisiteGroups.Should().BeEquivalentTo(next.PrerequisiteGroups);
        var poolDefinition = new ClientAchievementRequests.SaveAchievement(
            new ClientAchievementRequests.AchievementInfo("Surviving pool", 0),
            new ClientAchievementRequests.Requirement.DiffStar(default, 1,
                CategoryFilter: new ClientAchievementRequests.CategoryFilter.AllSelected([
                    categoryId, poolCategory.Id
                ])));
        var pool = (await client.Achievements.CreateAsync(contextId, poolDefinition)).Value!;
        ((ClientAchievementRequests.CategoryFilter.AllSelected)
                ((ClientAchievementRequests.Requirement.DiffStar)pool.Requirement).CategoryFilter!)
            .CategoryIds.Should().Equal(categoryId, poolCategory.Id);
        (await client.Achievements.GetForEditAsync(contextId, wall.Id)).Value.Should().BeEquivalentTo(wall);
        (await client.Achievements.UpdateAsync(contextId, wall.Id,
                (wall with { DiscordBindings = null }).ToSaveRequest()))
            .Value!.DiscordBindings.Should().BeNull();
        (await client.Achievements.GetViewAsync(wall.Id)).Value!.DiscordBindings.Should().BeNull();

        var refreshes = queue.Count;
        (await client.Achievements.DeleteWithConflictAsync(new ContextId(1), wall.Id)).Value.Should().BeFalse();
        var achievementConflict =
            (await client.Achievements.DeleteWithConflictAsync(contextId, wall.Id)).Error.Conflict!;
        achievementConflict.Code.Should().Be(ClientAchievementResponses.AchievementDeletionConflict.ErrorCode);
        achievementConflict.TraceId.Should().NotBeNullOrWhiteSpace();
        achievementConflict.References.Should().ContainSingle().Which.PrerequisiteIds.Should().Equal(wall.Id);
        achievementConflict.Dependencies.Should().ContainSingle().Which
            .Should().BeOfType<ClientAchievementResponses.DeletionReference.Prerequisite>()
            .Which.GroupId.Should().Be(next.PrerequisiteGroups.Single().Id);

        var categoryConflict = (await client.Categories.DeleteWithConflictAsync(contextId, categoryId)).Error.Conflict!;
        categoryConflict.Code.Should().Be(ClientAchievementResponses.AchievementDeletionConflict.MapPoolErrorCode);
        categoryConflict.Dependencies.Should().Contain(
                new ClientAchievementResponses.DeletionReference.RequiredXpCategory(wall.Id, "Wall", categoryId))
            .And.Contain(
                new ClientAchievementResponses.DeletionReference.MapPoolCategory(pool.Id, "Surviving pool",
                    categoryId));
        var poolConflict = (await client.Categories.DeleteWithConflictAsync(contextId, poolCategory.Id)).Error
            .Conflict!;
        poolConflict.Code.Should().Be(ClientAchievementResponses.AchievementDeletionConflict.MapPoolErrorCode);
        poolConflict.References.Should().BeEmpty();
        poolConflict.MapPoolReferences.Should().ContainSingle().Which.CategoryId.Should().Be(poolCategory.Id);
        poolConflict.Dependencies.Should().ContainSingle().Which.Should().Be(
            new ClientAchievementResponses.DeletionReference.MapPoolCategory(pool.Id, "Surviving pool",
                poolCategory.Id));
        (await client.Categories.GetByIdAsync(categoryId)).Value.Should().NotBeNull();
        queue.Count.Should().Be(refreshes);

        (await client.Achievements.UpdateAsync(contextId, next.Id, milestone with { PrerequisiteGroups = null }))
            .IsSuccess.Should().BeTrue();
        (await client.Achievements.UpdateAsync(contextId, pool.Id, poolDefinition with
        {
            Requirement = new ClientAchievementRequests.Requirement.DiffStar(default, 1)
        })).IsSuccess.Should().BeTrue();
        (await client.Achievements.DeleteWithConflictAsync(contextId, wall.Id)).Value.Should().BeTrue();
        (await client.Categories.DeleteWithConflictAsync(contextId, categoryId)).Value.Should().BeTrue();
        (await client.Categories.DeleteWithConflictAsync(contextId, poolCategory.Id)).Value.Should().BeTrue();
        (await client.Achievements.GetViewAsync(wall.Id)).Value.Should().BeNull();
    }
}