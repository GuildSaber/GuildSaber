using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders;

namespace GuildSaber.Api.Setup;

public static class ForwardedHeadersSetup
{
    private const int OriginSecretHexLength = 64;
    private const string OriginSecretKey = "ReverseProxy:CloudflareOriginSecret";
    private const string OriginHeader = "X-GuildSaber-Origin";

    private static readonly IPNetwork[] _privateNetworks =
    [
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("fc00::/7")
    ];

    public static WebApplicationBuilder AddTrustedProxies(this WebApplicationBuilder builder)
    {
        var proxies = builder.Configuration["ReverseProxy:TrustedProxies"];
        var secret = builder.Configuration[OriginSecretKey];

        // Older deployments enabled automatic forwarding, which clears the proxy allowlist.
        builder.Configuration["ForwardedHeaders_Enabled"] = "false";
        builder.Services.AddOptionsWithValidateOnStart<ForwardedHeadersOptions>()
            .PostConfigure(options => Configure(options, proxies))
            .Validate(options => string.IsNullOrEmpty(secret)
                                 || options.ForwardedHeaders != ForwardedHeaders.None
                                 && secret.Length == OriginSecretHexLength && secret.All(char.IsAsciiHexDigit),
                $"{OriginSecretKey} requires a trusted proxy and {OriginSecretHexLength} hexadecimal characters.");

        return builder;
    }

    public static IApplicationBuilder UseTrustedProxies(this WebApplication app)
    {
        var secret = app.Configuration[OriginSecretKey];

        app.Use((context, next) =>
        {
            var headers = context.Request.Headers;

            // Authenticate the Cloudflare zone. ASP.NET still checks the immediate peer and forwards one hop.
            if (headers.Remove(OriginHeader, out var origin)
                && origin is [string supplied] && MatchesSecret(secret, supplied)
                && headers["X-Forwarded-Proto"] is ["https"]
                && headers["CF-Connecting-IP"] is [string visitor]
                && !visitor.Contains('%') && IPAddress.TryParse(visitor, out var address))
                headers["X-Forwarded-For"] = address.ToString();

            return next(context);
        });

        return app.UseForwardedHeaders();
    }

    private static bool MatchesSecret(string? secret, string supplied)
        => !string.IsNullOrEmpty(secret) && CryptographicOperations.FixedTimeEquals(
            MemoryMarshal.AsBytes(secret.AsSpan()), MemoryMarshal.AsBytes(supplied.AsSpan()));

    private static void Configure(ForwardedHeadersOptions options, string? proxies)
    {
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.ForwardedHeaders = ForwardedHeaders.None;

        if (string.IsNullOrWhiteSpace(proxies)) return;

        foreach (var proxy in proxies.Split(',', StringSplitOptions.TrimEntries))
            if (IPAddress.TryParse(proxy, out var address)
                && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any))
                options.KnownProxies.Add(address);
            else if (IPNetwork.TryParse(proxy, out var network) && IsPrivateSubnet(network))
                options.KnownIPNetworks.Add(network);
            else
                throw new OptionsValidationException(Options.DefaultName, typeof(ForwardedHeadersOptions),
                    ["ReverseProxy:TrustedProxies must contain only proxy IP addresses or private subnets."]);

        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    }

    private static bool IsPrivateSubnet(IPNetwork network)
        => _privateNetworks.Any(range => network.BaseAddress.AddressFamily == range.BaseAddress.AddressFamily
                                         && network.PrefixLength > range.PrefixLength
                                         && range.Contains(network.BaseAddress));
}