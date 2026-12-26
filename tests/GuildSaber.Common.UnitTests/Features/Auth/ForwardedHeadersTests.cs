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

    private static WebApplication CreateHost(string? proxies, string peer = "127.0.0.1")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["ForwardedHeaders_Enabled"] = "true";
        builder.Configuration["ReverseProxy:TrustedProxies"] = proxies;
        builder.AddTrustedProxies();

        var app = builder.Build();

        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            return next(context);
        });
        app.UseForwardedHeaders();
        app.MapGet("/", (HttpContext context) => $"{context.Connection.RemoteIpAddress} {context.Request.Scheme}");

        return app;
    }
}