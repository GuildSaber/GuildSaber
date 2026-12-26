extern alias Client;
using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Features.Guilds;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Setup;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ApiClient = Client::GuildSaber.CSharpClient.GuildSaberClient;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public class RateLimitingTests
{
    [Test]
    public async Task Client_ShouldWaitForTheAdvertisedDelayBeforeRetryingAThrottledRead()
    {
        await using var app = CreateHost();
        var calls = 0;

        app.MapGet("/retry", (HttpContext context) =>
        {
            if (Interlocked.Increment(ref calls) > 1) return TypedResults.StatusCode(StatusCodes.Status200OK);

            context.Response.Headers.RetryAfter = "1";
            return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
        });
        await app.StartAsync();

        var uri = new Uri(app.Urls.Single());
        using var client = new ApiClient(uri, uri, authentication: null);
        var watch = Stopwatch.StartNew();

        await ExpectStatusAsync(client.HttpClient.GetAsync("retry"), HttpStatusCode.OK);
        calls.Should().Be(2);
        watch.Elapsed.Should().BeGreaterThan(TimeSpan.FromMilliseconds(900));
    }

    [Test]
    public async Task Client_ShouldOnlyRetryOnceAndNeverReplayWritesOrStackRetriesOnAnInjectedClient()
    {
        await using var app = CreateHost();
        var calls = 0;

        app.MapMethods("/busy", ["GET", "PUT"], (HttpContext context) =>
        {
            Interlocked.Increment(ref calls);
            context.Response.Headers.RetryAfter = "1";
            return TypedResults.StatusCode(StatusCodes.Status429TooManyRequests);
        });
        await app.StartAsync();

        var uri = new Uri(app.Urls.Single());
        using var client = new ApiClient(uri, uri, authentication: null);
        using var http = Client(app);
        using var injected = new ApiClient(http, uri, authentication: null);

        await ExpectStatusAsync(client.HttpClient.GetAsync("busy"), HttpStatusCode.TooManyRequests);
        calls.Should().Be(2);
        await ExpectStatusAsync(client.HttpClient.PutAsync("busy", null), HttpStatusCode.TooManyRequests);
        calls.Should().Be(3);
        await ExpectStatusAsync(injected.HttpClient.GetAsync("busy"), HttpStatusCode.TooManyRequests);
        calls.Should().Be(4);
    }

    [Test]
    public async Task CachedReads_ShouldStillCountAgainstEachVisitorsBudget()
    {
        await using var app = CreateHost("RequestBurst", "2");
        var calls = 0;

        app.MapGet("/shared", () => Interlocked.Increment(ref calls)).CachePublicRead();
        await app.StartAsync();

        using var first = Client(app);
        using var second = Client(app, "192.0.2.2");

        (await first.GetStringAsync("/shared")).Should().Be("1");
        (await first.GetStringAsync("/shared")).Should().Be("1");
        await ExpectStatusAsync(first.GetAsync("/shared"), HttpStatusCode.TooManyRequests);
        (await second.GetStringAsync("/shared")).Should().Be("1");
        calls.Should().Be(1);
    }

    [Test]
    public async Task CachedReads_ShouldVaryByPathQueryAndOriginAndSkipAuthenticatedPlayers()
    {
        await using var app = CreateHost();
        var calls = 0;

        app.MapGet("/shared/{id}", () => Interlocked.Increment(ref calls)).CachePublicRead();
        await app.StartAsync();

        using var guest = Client(app);
        using var player = Client(app, player: "1");
        const string path = "/shared/1?page=1&order=Asc";

        var page = await guest.GetStringAsync(path);

        (await guest.GetStringAsync(path)).Should().Be(page);
        (await guest.GetStringAsync("/shared/2?page=1&order=Asc")).Should().NotBe(page);
        (await guest.GetStringAsync("/shared/1?page=1&order=Desc")).Should().NotBe(page);
        (await player.GetStringAsync(path)).Should().NotBe(page);

        guest.DefaultRequestHeaders.Add("Origin", "https://website.test");
        using var allowed = await guest.GetAsync(path);

        (await allowed.Content.ReadAsStringAsync()).Should().NotBe(page);
        allowed.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("https://website.test");
        allowed.Headers.GetValues("Access-Control-Allow-Credentials").Should().Equal("true");

        guest.DefaultRequestHeaders.Remove("Origin");
        guest.DefaultRequestHeaders.Add("Origin", "https://unrelated.test");
        using var denied = await guest.GetAsync(path);

        denied.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
        denied.Headers.Contains("Access-Control-Allow-Credentials").Should().BeFalse();
    }

    [Test]
    [Arguments("?page=2", null, null)]
    [Arguments("?search=player", null, null)]
    [Arguments("?sortBy=Id&sortBy=Points", null, null)]
    [Arguments("", "Cookie", "session=example")]
    [Arguments("", "Authorization", "Basic dGVzdA==")]
    [Arguments("", "Cache-Control", "no-cache")]
    public async Task CachedReads_ShouldBypassUnsharedRequests(string query, string? header, string? value)
    {
        await using var app = CreateHost();
        var calls = 0;

        app.MapGet("/shared", () => Interlocked.Increment(ref calls)).CachePublicRead();
        await app.StartAsync();

        using var guest = Client(app);

        if (header is not null) guest.DefaultRequestHeaders.Add(header, value);

        (await guest.GetStringAsync($"/shared{query}")).Should().Be("1");
        (await guest.GetStringAsync($"/shared{query}")).Should().Be("2");
    }

    [Test]
    [Arguments(true, "192.0.2.1", "::ffff:192.0.2.1", "192.0.2.2")]
    [Arguments(true, "2001:db8:1::1", "2001:db8:1::2", "2001:db8:2::1")]
    [Arguments(false, "192.0.2.1", "192.0.2.2", "192.0.2.3")]
    public async Task ClientBurst_ShouldShareRoutesAndOnlySeparateAddressesBehindATrustedProxy(
        bool trusted, string address, string sameNetwork, string otherNetwork)
    {
        var authenticated = 0;
        await using var app = CreateHost("RequestBurst", trusted: trusted,
            authenticate: () => Interlocked.Increment(ref authenticated));

        await app.StartAsync();

        using var first = Client(app, address);
        using var same = Client(app, sameNetwork);
        using var other = Client(app, otherNetwork);

        await ExpectStatusAsync(first.GetAsync("/maps/1?page=1"), HttpStatusCode.OK);
        await ExpectStatusAsync(same.GetAsync("/players/2?page=2"), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(other.GetAsync("/maps/3"),
            trusted ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests);
        authenticated.Should().Be(trusted ? 2 : 1);
    }

    [Test]
    public async Task ClientBurst_ShouldSeparateCloudflareVisitorsAndIgnoreForgedAddresses()
    {
        var secret = new string('a', 64);
        var forged = new string('b', 64);
        await using var app = CreateHost("RequestBurst", originSecret: secret);

        await app.StartAsync();

        using var first = Visitor("2001:db8:1::1", secret);
        using var same = Visitor("2001:db8:1::2", secret);
        using var other = Visitor("2001:db8:2::1", secret);
        using var spoofed = Visitor("203.0.113.1", forged);
        using var rotated = Visitor("203.0.113.2", forged);

        await ExpectStatusAsync(first.GetAsync("/maps/1"), HttpStatusCode.OK);
        await ExpectStatusAsync(same.GetAsync("/maps/2"), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(other.GetAsync("/maps/3"), HttpStatusCode.OK);
        await ExpectStatusAsync(spoofed.GetAsync("/maps/4"), HttpStatusCode.OK);
        await ExpectStatusAsync(rotated.GetAsync("/maps/5"), HttpStatusCode.TooManyRequests);

        HttpClient Visitor(string address, string origin)
        {
            var client = Client(app);

            client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
            client.DefaultRequestHeaders.Add("X-GuildSaber-Origin", origin);
            client.DefaultRequestHeaders.Add("CF-Connecting-IP", address);
            return client;
        }
    }

    [Test]
    public async Task ClientBurst_ShouldAllowPreflightAndReportWhenTheClientCanRetry()
    {
        await using var app = CreateHost("RequestBurst");

        await app.StartAsync();

        using var client = Client(app);
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/maps/1");

        preflight.Headers.Add("Origin", "https://website.test");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");

        await ExpectStatusAsync(client.SendAsync(preflight), HttpStatusCode.NoContent);
        await ExpectStatusAsync(client.GetAsync("/maps/1"), HttpStatusCode.OK);

        using var rejected = await client.GetAsync("/maps/2");

        rejected.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (rejected.Headers.CacheControl?.NoStore).Should().BeTrue();
        rejected.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        var seconds = problem.GetProperty("retryAfterSeconds").GetInt32();

        problem.GetProperty("code").GetString().Should().Be("rate_limit");
        problem.GetProperty("status").GetInt32().Should().Be(429);
        seconds.Should().Be(1);
        (rejected.Headers.RetryAfter?.Delta).Should().Be(TimeSpan.FromSeconds(seconds));

        // Allow a second replenishment interval when the timer runs late under load.
        await Task.Delay(TimeSpan.FromSeconds(seconds * 2));
        await ExpectStatusAsync(client.GetAsync("/maps/2"), HttpStatusCode.OK);
    }

    [Test]
    [Arguments("1", "192.0.2.2", "2", "192.0.2.1")]
    [Arguments(null, "192.0.2.1", null, "192.0.2.2")]
    public async Task Writes_ShouldFollowThePlayerOrFallBackToTheClientAddress(
        string? player, string sameCallerAddress, string? otherPlayer, string otherCallerAddress)
    {
        await using var app = CreateHost("WriteBurst");

        await app.StartAsync();

        using var first = Client(app, player: player);
        using var same = Client(app, sameCallerAddress, player);
        using var other = Client(app, otherCallerAddress, otherPlayer);

        await ExpectStatusAsync(first.PutAsync("/maps/1", null), HttpStatusCode.OK);
        await ExpectStatusAsync(same.PutAsync("/maps/2", null), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(other.PutAsync("/maps/3", null), HttpStatusCode.OK);
        await ExpectStatusAsync(first.GetAsync("/maps/1"), HttpStatusCode.OK);
    }

    [Test]
    public async Task ExpensiveRequests_ShouldLimitLookupsAndAchievementWritesButAllowOrdinaryEdits()
    {
        const string achievements = "/contexts/2/achievements";
        var calls = 0;
        await using var app = CreateHost("ExpensiveBurst");

        AchievementEndpoints.MapEndpoints(app);
        app.MapPost("/lookup", () => Interlocked.Increment(ref calls)).WithExpensiveRequestLimit();
        await app.StartAsync();

        using var client = Client(app, player: "1");

        await ExpectStatusAsync(client.PostAsync("/lookup", null), HttpStatusCode.OK);
        await ExpectStatusAsync(client.PostAsync("/lookup", null), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(client.PostAsync(achievements, null), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(client.PutAsync($"{achievements}/1", null), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(client.DeleteAsync($"{achievements}/1"), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(client.PutAsync("/maps/1", null), HttpStatusCode.OK);
        calls.Should().Be(1);
    }

    [Test]
    public async Task SignIn_ShouldShareOneBudgetAcrossChallengeAndCallbacksButAllowLogout()
    {
        await using var app = CreateHost("SignInBurst", "3");
        var auth = app.MapGroup("/auth").WithSignInLimit();

        auth.MapGet("/login/cc", () => TypedResults.Ok());
        auth.MapGet("/callback/cc", () => TypedResults.Ok());
        app.MapGet("/signin-cc", () => TypedResults.Ok());
        app.MapPost("/auth/logout", () => TypedResults.Ok());
        await app.StartAsync();

        using var client = Client(app);

        await ExpectStatusAsync(client.GetAsync("/auth/login/cc"), HttpStatusCode.OK);
        await ExpectStatusAsync(client.GetAsync("/signin-cc"), HttpStatusCode.OK);
        await ExpectStatusAsync(client.GetAsync("/auth/callback/cc"), HttpStatusCode.OK);
        await ExpectStatusAsync(client.GetAsync("/signin-cc"), HttpStatusCode.TooManyRequests);
        await ExpectStatusAsync(client.PostAsync("/auth/logout", null), HttpStatusCode.OK);
    }

    [Test]
    public async Task DefaultLimits_ShouldAllowPageLoadsAndEditsFromASharedAddress()
    {
        await using var app = CreateHost();

        await app.StartAsync();

        using var first = Client(app, player: "1");
        using var second = Client(app, player: "2");
        await Task.WhenAll(Enumerable.Range(1, 32).Select(id =>
            ExpectStatusAsync(first.GetAsync($"/maps/{id}"), HttpStatusCode.OK)));
        await Task.WhenAll(Enumerable.Range(1, 10).Select(id =>
            ExpectStatusAsync(second.PutAsync($"/maps/{id}", null), HttpStatusCode.OK)));
    }

    [Test]
    [Arguments("MaxConcurrentRequests", HttpStatusCode.TooManyRequests)]
    [Arguments("MaxConcurrentRequestsPerClient", HttpStatusCode.OK)]
    public async Task ConcurrentLimit_ShouldRejectWithoutQueueingAndReleaseAfterCompletion(
        string limit, HttpStatusCode otherClientStatus)
    {
        await using var app = CreateHost(limit);
        var active = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        app.MapGet("/slow", async (CancellationToken token) =>
        {
            active.TrySetResult();
            await release.Task.WaitAsync(token);
        });
        await app.StartAsync();

        using var client = Client(app);
        using var other = Client(app, "192.0.2.2");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pending = client.GetAsync("/slow", timeout.Token);

        try
        {
            await active.Task.WaitAsync(timeout.Token);

            await ExpectStatusAsync(client.GetAsync("/maps/1", timeout.Token), HttpStatusCode.TooManyRequests);
            await ExpectStatusAsync(other.GetAsync("/maps/1", timeout.Token), otherClientStatus);
        }
        finally
        {
            release.TrySetResult();
            await ExpectStatusAsync(pending, HttpStatusCode.OK);
        }

        await ExpectStatusAsync(client.GetAsync("/maps/1", timeout.Token), HttpStatusCode.OK);
    }

    [Test]
    public async Task PlaylistDownloads_ShouldLeaveCapacityForPlayersAndEditsAcrossAddresses()
    {
        var authenticated = 0;
        await using var app = CreateHost(authenticate: () => Interlocked.Increment(ref authenticated));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var active = 0;

        app.MapGet("/achievements/{id}/playlist", async (CancellationToken token) =>
        {
            if (Interlocked.Increment(ref active) == 16) busy.TrySetResult();
            await release.Task.WaitAsync(token);
        }).WithPlaylistReadQueue();
        app.MapGet("/read", () => TypedResults.Ok()).WithPlayerReadQueue();
        await app.StartAsync();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        using var visitor = Client(app);
        var clients = Enumerable.Range(2, 10).Select(i => Client(app, $"192.0.2.{i}")).ToArray();
        var pending = Enumerable.Range(0, 160)
            .Select(i => clients[i % clients.Length].GetAsync($"/achievements/{i + 1}/playlist", token))
            .ToList();

        try
        {
            await busy.Task.WaitAsync(token);
            // Two Discord batches run, 128 downloads wait, and only the overflow is rejected.
            for (var i = 0; i < 16; i++)
            {
                var rejected = await Task.WhenAny(pending);

                pending.Remove(rejected);
                await ExpectStatusAsync(rejected, HttpStatusCode.TooManyRequests);
            }

            authenticated.Should().Be(16);
            await ExpectStatusAsync(visitor.GetAsync("/read", token), HttpStatusCode.OK);
            await ExpectStatusAsync(visitor.PutAsync("/maps/1", null, token), HttpStatusCode.OK);
            release.TrySetResult();
            foreach (var request in pending) await ExpectStatusAsync(request, HttpStatusCode.OK);

            await ExpectStatusAsync(visitor.GetAsync("/achievements/1/playlist", token), HttpStatusCode.OK);
        }
        finally
        {
            release.TrySetResult();
            foreach (var client in clients) client.Dispose();
        }
    }

    [Test]
    public async Task PlayerReads_ShouldQueueBeforeAuthenticationAndLeaveCapacityForEdits()
    {
        var authenticated = 0;
        await using var app = CreateHost("MaxConcurrentRequests", "2", maxQueuedReads: 1,
            authenticate: () => Interlocked.Increment(ref authenticated));
        var active = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        RankedScoreEndpoints.MapEndpoints(app);
        app.MapGet("/read", async (CancellationToken token) =>
        {
            active.TrySetResult();
            await release.Task.WaitAsync(token);
        }).WithPlayerReadQueue();
        await app.StartAsync();

        using var first = Client(app);
        using var second = Client(app, "192.0.2.2");
        using var third = Client(app, "192.0.2.3");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var pending = first.GetAsync("/read", token);
        Task<HttpResponseMessage> waiting;

        try
        {
            await active.Task.WaitAsync(token);

            var left = second.GetAsync("/read", token);
            var right = third.GetAsync("/read", token);
            var rejected = await Task.WhenAny(left, right);

            waiting = rejected == left ? right : left;
            using var response = await rejected;
            response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(1));
            response.Headers.CacheControl!.NoStore.Should().BeTrue();

            await ExpectStatusAsync(first.GetAsync("/contexts/2/ranked-scores", token),
                HttpStatusCode.TooManyRequests);

            // A profile issues these reads alongside its stats. They must not take the remaining edit slot.
            foreach (var player in new[] { "1", "@me" })
            {
                var scores = $"/players/{player}/contexts/2/ranked-scores";

                await ExpectStatusAsync(first.GetAsync(scores, token), HttpStatusCode.TooManyRequests);
                await ExpectStatusAsync(first.GetAsync($"{scores}-with-ranked-map", token),
                    HttpStatusCode.TooManyRequests);
            }

            authenticated.Should().Be(1);
            await ExpectStatusAsync(first.PutAsync("/maps/1", null, token), HttpStatusCode.OK);
        }
        finally
        {
            release.TrySetResult();
            await ExpectStatusAsync(pending, HttpStatusCode.OK);
        }

        await ExpectStatusAsync(waiting, HttpStatusCode.OK);
        authenticated.Should().Be(3);
    }

    [Test]
    [Arguments("MaxConcurrentRequestsPerClient", 1)]
    [Arguments("MaxConcurrentRequests", 0)]
    public async Task PlayerReads_ShouldRespectTheAddressLimitAndAllowDisablingTheQueue(string limit, int queue)
    {
        await using var app = CreateHost(limit, maxQueuedReads: queue);
        var active = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        app.MapGet("/read", async (CancellationToken token) =>
        {
            active.TrySetResult();
            await release.Task.WaitAsync(token);
        }).WithPlayerReadQueue();
        await app.StartAsync();

        using var client = Client(app);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pending = client.GetAsync("/read", timeout.Token);

        try
        {
            await active.Task.WaitAsync(timeout.Token);
            await ExpectStatusAsync(client.GetAsync("/read", timeout.Token), HttpStatusCode.TooManyRequests);
        }
        finally
        {
            release.TrySetResult();
            await ExpectStatusAsync(pending, HttpStatusCode.OK);
        }

        await ExpectStatusAsync(client.GetAsync("/read", timeout.Token), HttpStatusCode.OK);
    }

    [Test]
    public async Task Configuration_ShouldRejectZeroCapacityAtStartup()
    {
        var builder = WebApplication.CreateBuilder();

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["RateLimits:MaxConcurrentRequests"] = "0";
        builder.AddRequestLimits();

        await using var app = builder.Build();
        var start = () => app.StartAsync();

        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    private static WebApplication CreateHost(
        string? limit = null, string value = "1", bool trusted = true, Action? authenticate = null,
        string? originSecret = null, int? maxQueuedReads = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["ReverseProxy:TrustedProxies"] = trusted ? "127.0.0.1" : null;
        builder.Configuration["ReverseProxy:CloudflareOriginSecret"] = originSecret;
        if (limit is not null) builder.Configuration[$"RateLimits:{limit}"] = value;
        if (maxQueuedReads is not null)
        {
            builder.Configuration["RateLimits:MaxConcurrentPlayerReads"] = "1";
            builder.Configuration["RateLimits:MaxQueuedPlayerReads"] = maxQueuedReads.ToString();
        }

        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.WithOrigins("https://website.test").AllowCredentials().AllowAnyMethod().AllowAnyHeader()));
        builder.Services.AddOutputCache();
        builder.Services.AddDbContext<ServerDbContext>();
        builder.Services.AddGuildsFeature();
        builder.AddTrustedProxies().AddRequestLimits();

        var app = builder.Build();

        app.UseTrustedProxies().UseCors().UseClientRateLimits();
        app.Use((context, next) =>
        {
            authenticate?.Invoke();

            if (context.Request.Headers["X-Test-Player"].FirstOrDefault() is { } player)
                context.User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(AuthConstants.PlayerIdClaimType, player)], "test"));

            return next(context);
        });
        app.UseRateLimiter().UseOutputCache();
        app.MapGet("/maps/{id}", () => TypedResults.Ok());
        app.MapGet("/players/{id}", () => TypedResults.Ok());
        app.MapPut("/maps/{id}", () => TypedResults.Ok());

        return app;
    }

    private static HttpClient Client(WebApplication app, string address = "192.0.2.1", string? player = null)
    {
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        if (player is not null) client.DefaultRequestHeaders.Add("X-Test-Player", player);

        return client;
    }

    private static async Task ExpectStatusAsync(Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        using var response = await request;

        response.StatusCode.Should().Be(expected);
    }
}