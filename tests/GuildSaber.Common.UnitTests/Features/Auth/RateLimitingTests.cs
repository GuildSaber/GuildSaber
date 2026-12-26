using System.Net;
using System.Security.Claims;
using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth;
using GuildSaber.Api.Setup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public class RateLimitingTests
{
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
    public async Task ProviderRequests_ShouldStopBeforeStartingWorkAndLeaveOrdinaryEditsAvailable()
    {
        var calls = 0;
        await using var app = CreateHost("ExpensiveBurst");

        app.MapPost("/lookup", () => Interlocked.Increment(ref calls)).WithExpensiveRequestLimit();
        await app.StartAsync();

        using var client = Client(app, player: "1");

        await ExpectStatusAsync(client.PostAsync("/lookup", null), HttpStatusCode.OK);
        await ExpectStatusAsync(client.PostAsync("/lookup", null), HttpStatusCode.TooManyRequests);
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
        string? originSecret = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["ReverseProxy:TrustedProxies"] = trusted ? "127.0.0.1" : null;
        builder.Configuration["ReverseProxy:CloudflareOriginSecret"] = originSecret;
        if (limit is not null) builder.Configuration[$"RateLimits:{limit}"] = value;
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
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
        app.UseRateLimiter();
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