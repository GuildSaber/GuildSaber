using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Auth.CubeCommunity;
using GuildSaber.Api.Features.Auth.CubeCommunity.Http;
using GuildSaber.Api.Features.Auth.Sessions.Http;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Contexts.Server;
using LinqKit;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using MyCSharp.HttpUserAgentParser.AspNetCore.DependencyInjection;
using MyCSharp.HttpUserAgentParser.DependencyInjection;
using Npgsql;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public partial class CubeCommunitySignInTests
{
    private sealed class Issuer(RsaSecurityKey key) : HttpMessageHandler
    {
        private DateTime _issuedAt = DateTime.UtcNow.AddMinutes(-1);

        public string Name { get; set; } = "Alice";
        public string Subject { get; set; } = "alice";
        public Account[]? Accounts { get; set; }
        public string? DiscordId { get; set; }
        public object? GameAccount { get; set; }
        public string Nonce { get; set; } = "";
        public string CodeChallenge { get; set; } = "";
        public string? Invalid { get; set; }
        public bool SameIssueTime { get; set; }

        public void Configure(OpenIdConnectOptions options)
        {
            options.Configuration = new OpenIdConnectConfiguration
            {
                Issuer = CubeCommunityDefaults.Issuer,
                AuthorizationEndpoint = "https://issuer.invalid/authorize",
                TokenEndpoint = "https://issuer.invalid/token",
                SigningKeys = { key }
            };
            options.Backchannel = new HttpClient(this);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                     CancellationToken token)
        {
            var form = HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(token));

            form["client_secret"].Should().BeNull();
            form["redirect_uri"].Should().Be("http://localhost:5042/signin-cc");
            var verifier = Encoding.ASCII.GetBytes(form["code_verifier"]!);

            Base64UrlEncoder.Encode(SHA256.HashData(verifier)).Should().Be(CodeChallenge);
            var claims = new Dictionary<string, object>
            {
                ["sub"] = Subject, ["name"] = Name, ["nonce"] = Invalid == "nonce" ? "invalid" : Nonce
            };

            if (Accounts is not null)
                claims["linked_accounts"] = JsonSerializer.SerializeToElement(Accounts, JsonSerializerOptions.Web);
            if (DiscordId is not null) claims["discord_id"] = DiscordId;
            if (GameAccount is not null) claims["game_account"] = JsonSerializer.SerializeToElement(GameAccount);

            if (!SameIssueTime) _issuedAt = _issuedAt.AddSeconds(1);
            var jwt = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Invalid == "issuer" ? "https://invalid.invalid" : CubeCommunityDefaults.Issuer,
                Audience = Invalid == "audience" ? "invalid" : CubeCommunityDefaults.LocalClientId,
                Claims = claims,
                IssuedAt = _issuedAt,
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
                NotBefore = DateTime.UtcNow.AddHours(-2),
                Expires = DateTime.UtcNow.AddHours(Invalid == "expiry" ? -1 : 1)
            });

            if (Invalid == "signature")
                jwt = jwt[..^5] + "abcde";

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { id_token = jwt, access_token = "opaque", token_type = "Bearer" })
            };
        }
    }

    private sealed class RecordingQueue : IBackgroundTaskQueue
    {
        private readonly ConcurrentQueue<Func<CancellationToken, ValueTask>> _items = new();
        public int Count => _items.Count;

        public ValueTask QueueBackgroundWorkItemAsync(Func<CancellationToken, ValueTask> workItem)
        {
            _items.Enqueue(workItem);
            return ValueTask.CompletedTask;
        }

        public ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken cancellationToken)
            => _items.TryDequeue(out var item) ? ValueTask.FromResult(item) : throw new InvalidOperationException();

        public async ValueTask RunNextAsync() => await (await DequeueAsync(default))(default);
    }

    private sealed class BeatLeaderHandler(Func<HttpResponseMessage> profile) : HttpMessageHandler
    {
        public ConcurrentQueue<string> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;

            Requests.Enqueue(path);
            return Task.FromResult(path.EndsWith("/scores")
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : profile());
        }
    }

    private static string GetTicketCookie(HttpResponseMessage callback)
        => callback.Headers
            .GetValues("Set-Cookie")
            .Single(x => x.StartsWith("GuildSaber.CubeCommunity="))
            .Split(';')[0];

    private static async Task<HttpStatusCode> CompleteTicketAsync(HttpClient client, HttpResponseMessage callback)
    {
        using var browser = new HttpClient(new HttpClientHandler { UseCookies = false })
        {
            BaseAddress = client.BaseAddress
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, callback.Headers.Location);

        request.Headers.UserAgent.ParseAdd("Mozilla/5.0");
        request.Headers.Add("Cookie", GetTicketCookie(callback));
        using var response = await browser.SendAsync(request);

        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> SignInAsync(
        HttpClient client, Issuer issuer, bool redirect = true, bool link = false)
        => await client.GetAsync((await GetCallbackAsync(client, issuer, redirect, link)).Headers.Location);

    private static async Task<HttpResponseMessage> GetCallbackAsync(
        HttpClient client, Issuer issuer, bool redirect = true, bool link = false)
    {
        var route = link ? "/auth/link/cc" : "/auth/login/cc";
        var challenge =
            await client.GetAsync(redirect ? $"{route}?returnUrl={Uri.EscapeDataString(ReturnUrl)}" : route);

        challenge.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var query = HttpUtility.ParseQueryString(challenge.Headers.Location!.Query);

        query["client_id"].Should().Be(CubeCommunityDefaults.LocalClientId);
        query["redirect_uri"].Should().Be("http://localhost:5042/signin-cc");
        query["code_challenge_method"].Should().Be("S256");
        if (link) query["prompt"].Should().Be("login");
        issuer.Nonce = query["nonce"]!;
        issuer.CodeChallenge = query["code_challenge"]!;
        var state = issuer.Invalid == "state" ? "invalid" : query["state"];
        var result = issuer.Invalid == "denied" ? "error=access_denied" : "code=code";
        var response = await client.GetAsync($"/signin-cc?{result}&state={Uri.EscapeDataString(state!)}");

        if (issuer.Invalid is null)
        {
            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            response.Headers.Location!.OriginalString.Should()
                .Be(link ? "/auth/callback/link/cc" : "/auth/callback/cc");
        }

        return response;
    }

    private static async Task RunAsync(
        Func<HttpClient, Issuer, ServerDbContext, RecordingQueue, Task> test, int maxSessions = 5,
        bool allowRegistration = true, BeatLeaderHandler? beatLeader = null, PlatformPlayerLookup? lookup = null)
    {
        var connection = new NpgsqlConnectionStringBuilder(await PostgresTestServer.GetConnectionStringAsync())
        {
            Database = $"guildsaber_auth_test_{Guid.NewGuid():N}", Pooling = false
        };
        var optionsBuilder = new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

        optionsBuilder.WithExpressionExpanding();

        var options = optionsBuilder.Options;
        await using var db = new ServerDbContext(options);

        try
        {
            await db.Database.MigrateAsync();
            using var rsa = RSA.Create(2048);
            var issuer = new Issuer(new RsaSecurityKey(rsa) { KeyId = "cc-test" });
            var queue = new RecordingQueue();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });

            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration["AuthSettings:AllowLocalHttp"] = "true";
            builder.Configuration["AuthSettings:CubeCommunity:ClientId"] = CubeCommunityDefaults.LocalClientId;
            builder.Configuration["AuthSettings:CubeCommunity:AllowRegistration"] = allowRegistration.ToString();
            builder.Services.AddOptions<CubeCommunityAuthSettings>().BindConfiguration("AuthSettings:CubeCommunity");
            builder.Services.AddScoped(_ => new ServerDbContext(options));
            builder.AddAuthFeature();
            builder.Services.AddSingleton<IBackgroundTaskQueue>(queue);
            if (beatLeader is not null)
                builder.Services
                    .AddSingleton(_ => new HttpClient(beatLeader) { BaseAddress = new Uri("https://beatleader.test/") })
                    .AddTransient<BeatLeaderApi>()
                    .AddTransient<ScoreSaberApi>()
                    .AddSingleton<IHeavyBackgroundTaskQueue>(new HeavyBackgroundTaskQueue(8))
                    .AddScoped<HmdResolverService>()
                    .AddScoped<ControllerResolverService>()
                    .AddScoped<PointCurveService>()
                    .AddTransient<ScoreAddOrUpdatePipeline>()
                    .AddTransient<MemberStatsPipeline>()
                    .AddTransient<MemberPointStatsPipeline>()
                    .AddTransient<MemberAchievementStatsPipeline>()
                    .AddTransient<BeatLeaderProfilePipeline>()
                    .AddTransient<PlayerScoresPipeline>();

            if (lookup is null) builder.Services.AddSingleton<PlatformPlayerLookup>();
            else builder.Services.AddSingleton(lookup);

            builder.Services.AddHybridCache();
            builder.Services.AddHttpContextAccessor().AddHttpUserAgentParser().AddHttpUserAgentParserAccessor();
            builder.Services.Configure<OpenIdConnectOptions>(CubeCommunityDefaults.AuthenticationScheme,
                issuer.Configure);
            builder.Services.AddOptions<ManagerSettings>().BindConfiguration("AuthSettings:Manager");
            builder.Configuration["AuthSettings:Manager:SteamIds:0"] = Steam;
            builder.Configuration["AuthSettings:Session:ExpireAfter"] = "01:00:00";
            builder.Configuration["AuthSettings:Session:MaxSessionCount"] = maxSessions.ToString();
            builder.Configuration["AuthSettings:SessionCookie:SigningKey"] = new string('s', 64);
            builder.Configuration["AuthSettings:SessionCookie:Issuer"] = "GuildSaber";
            builder.Configuration["AuthSettings:SessionCookie:Audience"] = "GuildSaber";
            builder.Services.AddOptions<SessionSettings>().BindConfiguration("AuthSettings:Session");
            builder.Services.AddOptions<SessionCookieAuthSettings>().BindConfiguration("AuthSettings:SessionCookie");

            await using var app = builder.Build();

            app.UseAuthentication();
            app.UseAuthorization();
            CubeCommunityEndpoints.MapEndpoints(app);
            SessionEndpoints.MapEndpoints(app);
            await app.StartAsync();
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(app.Urls.Single())
            };

            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
            await test(client, issuer, db, queue);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}