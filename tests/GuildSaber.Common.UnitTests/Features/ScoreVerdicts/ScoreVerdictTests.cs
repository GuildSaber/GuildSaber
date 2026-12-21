extern alias Client;
using System.Drawing;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.CustomApiKey;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;
using GuildSaber.Api.Features.LegacyGS.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Api.Setup;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.LegacyGuildSaber;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Guilds.ScoreVerdicts;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Point = GuildSaber.Database.Models.Server.Guilds.Points.Point;
using ReviewStatus = Client::GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http.ScoreVerdictRequests.ReviewStatus;

namespace GuildSaber.Common.UnitTests.Features.ScoreVerdicts;

public sealed class ScoreVerdictTests
{
    private sealed class Moderator(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            => Task.FromResult(Request.Headers.ContainsKey("X-Test-Moderator")
                ? AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(AuthConstants.GuildPermissionClaimType("2"), "ScoringTeam")], Scheme.Name)),
                    Scheme.Name))
                : AuthenticateResult.NoResult());
    }

    private sealed class LegacyDecisions(bool scoreSaberOnly, DateTimeOffset reviewedAt) : HttpMessageHandler
    {
        public int Lookups { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Lookups++;
            if (request.RequestUri!.AbsolutePath.StartsWith("/leaderboards/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        playerScore = new
                            { state = 1, baseScore = 600, unixTimeSet = reviewedAt.ToUnixTimeSeconds().ToString() }
                    })
                });

            if (scoreSaberOnly)
                request.RequestUri!.PathAndQuery.Should().Contain("/2/0/1/").And
                    .Contain("scoresaberid=76561198126131670");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(request.RequestUri!.AbsolutePath.EndsWith("/600") ? 1 : 2)
            });
        }
    }

    [Test]
    public async Task Verdicts_ShouldRequireAdmissionForNewDecisionsAndKeepExistingDecisions()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var guildId = new GuildId(2);
        var original = await database.AddScoreAsync(1, 600);
        var another = await database.AddScoreAsync(2, 700);
        await using var services = new ServiceCollection().BuildServiceProvider();
        var verdicts = new ScoreVerdictService(db, TimeProvider.System, new BackgroundTaskQueue(10),
            services.GetRequiredService<IServiceScopeFactory>());

        (await verdicts.SetAsync(guildId, original.Id, ScoreVerdictDecision.Accepted, false, CancellationToken.None))
            .Value.Should().Be(ScoreVerdictService.WriteOutcome.Created);

        foreach (var state in new[] { Member.EJoinState.Requested, Member.EJoinState.Refused })
        {
            await db.Members.ExecuteUpdateAsync(x => x.SetProperty(m => m.JoinState, state));
            (await verdicts.SetAsync(guildId, another.Id, ScoreVerdictDecision.Refused, false, CancellationToken.None))
                .Error.Should().Be(ScoreVerdictService.WriteError.ScoreNotRankedInGuild);
        }

        (await db.GuildScoreVerdicts.SingleAsync()).Decision.Should().Be(ScoreVerdictDecision.Accepted);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyBackfill_ShouldSaveOneVerdictPerRawScoreBeforeRankingAndKeepLocalDecisions(
        bool scoreSaberOnly)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var player = await db.Players
            .AsTracking()
            .SingleAsync();

        player.LinkedAccounts = player.LinkedAccounts with
        {
            SteamId = SteamId.TryCreate(76561198126131670).Value,
            BeatLeaderId = scoreSaberOnly ? null : BeatLeaderId.TryCreate(76561198126131670).Value,
            ScoreSaberId = ScoreSaberId.TryCreate(76561198126131670).Value
        };
        await db.SaveChangesAsync();
        await db.RankedMaps.ExecuteUpdateAsync(x => x.SetProperty(m => m.Requirements.NeedConfirmation, true));
        await db.SongDifficulties.ExecuteUpdateAsync(x
            => x.SetProperty(d => d.BLLeaderboardId, BLLeaderboardId.CreateUnsafe("1")));
        var accepted = await database.AddScoreAsync(1, 600);
        await database.AddScoreAsync(2, 700, beatLeader: false);
        await database.AddScoreAsync(100, 600);
        var source = new LegacyDecisions(scoreSaberOnly, accepted.SetAt);
        using var http = new HttpClient(source);
        await using var services = new ServiceCollection().BuildServiceProvider();
        var verdicts = new ScoreVerdictService(db, TimeProvider.System, new BackgroundTaskQueue(10),
            services.GetRequiredService<IServiceScopeFactory>());
        var import = new LegacyGuildSaberScoreVerdictImportPipeline(db, new LegacyGuildSaberApi(http), verdicts,
            NullLogger<LegacyGuildSaberScoreVerdictImportPipeline>.Instance);

        await import.ExecuteAsync(new GuildId(2), player.Id, CancellationToken.None);
        var decisions = await db.GuildScoreVerdicts
            .OrderBy(x => x.ScoreId)
            .Select(x => x.Decision)
            .ToArrayAsync();
        decisions.Should().Equal(ScoreVerdictDecision.Accepted, ScoreVerdictDecision.Refused);

        await verdicts.SetAsync(new GuildId(2), accepted.Id, ScoreVerdictDecision.Refused, false,
            CancellationToken.None);
        await import.ExecuteAsync(new GuildId(2), player.Id, CancellationToken.None);
        source.Lookups.Should().Be(4);
        (await db.GuildScoreVerdicts.CountAsync(x => x.Decision == ScoreVerdictDecision.Refused)).Should().Be(2);
    }

    [Test]
    public async Task LegacyBackfill_ShouldContinueAfterAFullPageOfImportedVerdicts()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var player = await db.Players.AsTracking().SingleAsync();

        player.LinkedAccounts = player.LinkedAccounts with
        {
            BeatLeaderId = BeatLeaderId.TryCreate(76561198126131670).Value
        };
        await db.SaveChangesAsync();
        await db.RankedMaps.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.Requirements.NeedConfirmation, true));
        await db.SongDifficulties.ExecuteUpdateAsync(setters =>
            setters.SetProperty(x => x.BLLeaderboardId, BLLeaderboardId.CreateUnsafe("1")));

        const int scoreCount = 129;
        for (var id = 1; id <= scoreCount; id++)
            await database.AddScoreAsync(id, 500 + id);

        var source = new LegacyDecisions(scoreSaberOnly: false, default);
        using var http = new HttpClient(source);
        await using var services = new ServiceCollection().BuildServiceProvider();
        var verdicts = new ScoreVerdictService(db, TimeProvider.System, new BackgroundTaskQueue(scoreCount),
            services.GetRequiredService<IServiceScopeFactory>());
        var import = new LegacyGuildSaberScoreVerdictImportPipeline(db, new LegacyGuildSaberApi(http), verdicts,
            NullLogger<LegacyGuildSaberScoreVerdictImportPipeline>.Instance);

        await import.ExecuteAsync(null, null, CancellationToken.None);

        source.Lookups.Should().Be(scoreCount);
        (await db.GuildScoreVerdicts.CountAsync()).Should().Be(scoreCount);
    }

    [Test]
    public async Task VerdictResource_ShouldScopeWritesAndAllowOnlyOneFirstReviewer()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var play = await database.AddScoreAsync(1, 600);
        var db = database.Context;
        var guild = new GuildId(2);
        var context = new ContextId(2);
        var otherGuild = new GuildId(1);
        db.AddRange(new Guild
        {
            Id = otherGuild,
            Info = GuildInfo.TryCreate("Challenge Saber", "CS", "Second guild", Color.White, play.SetAt).Value,
            Requirements = default,
            Status = Guild.EGuildStatus.Unverified,
            DiscordInfo = default
        }, new GuildScoreVerdict
        {
            GuildId = otherGuild,
            ScoreId = play.Id,
            Decision = ScoreVerdictDecision.Refused,
            DecidedAt = play.SetAt
        });
        await db.RankedMaps.ExecuteUpdateAsync(x => x.SetProperty(m => m.Requirements.NeedConfirmation, true));
        var point = await db.Points.SingleAsync();
        db.Points.Add(new Point
        {
            Id = new Point.PointId(4),
            GuildId = guild,
            Info = PointInfo.TryCreate("CPP", "Pass points").Value,
            CurveSettings = point.CurveSettings
        });
        foreach (var pointId in new[] { point.Id, new Point.PointId(4) })
            db.RankedScores.Add(new PendingRankedScore
            {
                GuildId = guild,
                ContextId = context,
                RankedMapId = new RankedMapId(1),
                PointId = pointId,
                PlayerId = play.PlayerId,
                ScoreId = play.Id,
                SongDifficultyId = play.SongDifficultyId,
                PrevScoreId = null,
                EffectiveScore = EffectiveScore.CreateUnsafe(600).Value,
                RawPoints = RawPoints.CreateUnsafe(42).Value,
                EditedAt = play.SetAt,
                IsSelected = false
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.AddApiDefaults();
        builder.Services.AddAuthentication(SessionCookieDefaults.AuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, Moderator>(SessionCookieDefaults.AuthenticationScheme, _ => { })
            .AddScheme<AuthenticationSchemeOptions, Moderator>(BasicAuthenticationDefaults.AuthenticationScheme,
                _ => { });
        builder.Services.AddAuthorizationBuilder().AddGuildAuthorizationPolicies();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddHybridCache();
        builder.Services.AddSingleton<IAuthorizationHandler, GuildPermissionHandler>();
        builder.Services.AddSingleton(database);
        builder.Services.AddScoped(provider => provider.GetRequiredService<PointCurveTestDatabase>().CreateContext());
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IBackgroundTaskQueue>(new BackgroundTaskQueue(10));
        builder.Services.AddScoped<ScoreVerdictService>();
        await using var app = builder.Build();
        ScoreVerdictEndpoints.MapEndpoints(app);
        await app.StartAsync();

        var uri = new Uri(app.Urls.Single());
        using var client = new Client::GuildSaber.CSharpClient.GuildSaberClient(uri, uri, null);
        const string route = "guilds/2/scores/1/verdict";
        (await client.HttpClient.GetAsync(route)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        client.HttpClient.DefaultRequestHeaders.Add("X-Test-Moderator", "true");
        (await client.HttpClient.PutAsJsonAsync("guilds/1/scores/1/verdict", new { decision = "Accepted" })).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        (await client.HttpClient.PutAsJsonAsync(route, new { decision = 99 })).StatusCode.Should()
            .Be(HttpStatusCode.BadRequest);
        (await client.HttpClient.PutAsJsonAsync(route, new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var pending = (await client.Scores.GetReviewsAsync(context, ReviewStatus.Pending)).Value;
        pending.TotalCount.Should().Be(1);
        pending.Data.Should().ContainSingle().Which.Verdict.Should().BeNull();

        var firstReviews = await Task.WhenAll(
            client.Scores.SetVerdictAsync(guild, play.Id, ScoreVerdictDecision.Accepted, createOnly: true),
            client.Scores.SetVerdictAsync(guild, play.Id, ScoreVerdictDecision.Accepted, createOnly: true));
        firstReviews.Select(x => x.Value).Should().BeEquivalentTo([true, false]);
        var first = (await client.Scores.GetVerdictAsync(guild, play.Id)).Value!;
        (await client.Scores.GetReviewsAsync(context, ReviewStatus.Pending)).Value.Data.Should().BeEmpty();
        var reviewed = (await client.Scores.GetReviewsAsync(context, ReviewStatus.Reviewed, scoreId: play.Id)).Value;
        reviewed.Data.Should().ContainSingle().Which.Verdict.Should().Be(first);
        first.Decision.Should().Be(ScoreVerdictDecision.Accepted);
        (await client.Scores.SetVerdictAsync(guild, play.Id, first.Decision)).Value.Should().BeTrue();
        (await client.Scores.GetVerdictAsync(guild, play.Id)).Value!.DecidedAt.Should().Be(first.DecidedAt);
        (await client.Scores.SetVerdictAsync(guild, play.Id, ScoreVerdictDecision.Refused)).Value.Should().BeTrue();
        (await db.GuildScoreVerdicts.SingleAsync(x => x.GuildId == guild)).Decision.Should()
            .Be(ScoreVerdictDecision.Refused);
        (await client.Scores.RemoveVerdictAsync(guild, play.Id)).Value.Should().BeTrue();
        (await client.Scores.GetVerdictAsync(guild, play.Id)).Value.Should().BeNull();
        (await client.Scores.GetReviewsAsync(context, ReviewStatus.Pending)).Value.Data.Should().ContainSingle();
        (await client.Scores.RemoveVerdictAsync(guild, play.Id)).Value.Should().BeFalse();
        var remaining = await db.GuildScoreVerdicts.SingleAsync();
        remaining.GuildId.Should().Be(otherGuild);
        remaining.Decision.Should().Be(ScoreVerdictDecision.Refused);
    }
}