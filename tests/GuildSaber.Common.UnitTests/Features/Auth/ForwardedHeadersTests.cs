using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Setup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuildSaber.Common.UnitTests.Features.Auth;

public class ForwardedHeadersTests
{
    private const string OriginSecret = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Test]
    [Arguments(null, "127.0.0.1", "127.0.0.1 http")]
    [Arguments("", "127.0.0.1", "127.0.0.1 http")]
    [Arguments("10.2.3.4", "127.0.0.1", "127.0.0.1 http")]
    [Arguments("10.2.3.4, 127.0.0.1", "127.0.0.1", "10.2.3.4 https")]
    [Arguments("172.20.1.0/24", "172.20.1.5", "10.2.3.4 https")]
    [Arguments("172.20.1.0/24", "::ffff:172.20.1.5", "10.2.3.4 https")]
    [Arguments("172.20.1.0/24", "172.20.2.5", "172.20.2.5 http")]
    [Arguments("fd00:1::/64", "fd00:1::4", "10.2.3.4 https")]
    public async Task Forwarding_ShouldTrustOnlyOneConfiguredHopEvenWithLegacySettings(
        string? proxies, string peer, string expected)
    {
        await using var app = CreateHost(proxies, peer);

        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.1, 10.2.3.4");
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "http, https");

        (await client.GetStringAsync("/")).Should().Be(expected);
    }

    [Test]
    [Arguments(OriginSecret, "::ffff:172.20.1.5", OriginSecret, "203.0.113.1", "203.0.113.1 https")]
    [Arguments(OriginSecret, "172.20.1.6", OriginSecret, "203.0.113.1", "172.20.1.6 http")]
    [Arguments(null, "172.20.1.5", OriginSecret, "203.0.113.1", "192.0.2.1 https")]
    [Arguments("", "172.20.1.5", OriginSecret, "203.0.113.1", "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", null, "203.0.113.1", "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", OriginSecret + ", " + OriginSecret, "203.0.113.1", "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", OriginSecret, null, "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", OriginSecret, "invalid", "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", OriginSecret, "2001:db8::1%1", "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", OriginSecret, "203.0.113.1, 203.0.113.2", "192.0.2.1 https")]
    [Arguments(OriginSecret, "172.20.1.5", OriginSecret, "203.0.113.1", "192.0.2.1 http", "http")]
    public async Task Cloudflare_ShouldRequireATrustedProxyAndAuthenticatedVisitorHeader(
        string? secret, string peer, string? origin, string? visitor, string expected, string scheme = "https")
    {
        await using var app = CreateHost("172.20.1.5", peer, secret);

        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        client.DefaultRequestHeaders.Add("X-Forwarded-For", "198.51.100.1, 192.0.2.1");
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", scheme);
        if (origin is not null) client.DefaultRequestHeaders.Add("X-GuildSaber-Origin", origin);
        if (visitor is not null) client.DefaultRequestHeaders.Add("CF-Connecting-IP", visitor);

        (await client.GetStringAsync("/")).Should().Be(expected);
    }

    [Test]
    [Arguments("unknown")]
    [Arguments("0.0.0.0")]
    [Arguments("127.0.0.1,0.0.0.0/0")]
    [Arguments("::/0")]
    [Arguments("10.0.0.0/8")]
    [Arguments("203.0.113.0/24")]
    public async Task Forwarding_ShouldRejectUnsafeSettingsAtStartup(string proxies)
    {
        await using var app = CreateHost(proxies);
        var start = () => app.StartAsync();

        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    [Test]
    [Arguments(null, OriginSecret)]
    [Arguments("127.0.0.1", "abcd")]
    [Arguments("127.0.0.1", "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public async Task Cloudflare_ShouldRejectAnInvalidSecretOrMissingProxyAtStartup(string? proxies, string secret)
    {
        await using var app = CreateHost(proxies, secret: secret);
        var start = () => app.StartAsync();

        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    private static WebApplication CreateHost(string? proxies, string peer = "127.0.0.1", string? secret = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["ForwardedHeaders_Enabled"] = "true";
        builder.Configuration["ReverseProxy:TrustedProxies"] = proxies;
        builder.Configuration["ReverseProxy:CloudflareOriginSecret"] = secret;
        builder.AddTrustedProxies();

        var app = builder.Build();

        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            return next(context);
        });
        app.UseTrustedProxies();
        app.MapGet("/", (HttpContext context) =>
        {
            context.Request.Headers.ContainsKey("X-GuildSaber-Origin").Should().BeFalse();
            return $"{context.Connection.RemoteIpAddress} {context.Request.Scheme}";
        });

        return app;
    }
}