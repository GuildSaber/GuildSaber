using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Auth.CubeCommunity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Setup;

public static class RateLimitingSetup
{
    private sealed class SignIn;
    private sealed class ExpensiveRequest;

    private readonly record struct Client(IPAddress Address, bool SignIn);
    private readonly record struct Caller(PlayerId? Player, IPAddress? Address, bool Expensive);

    public static WebApplicationBuilder AddRequestLimits(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptionsWithValidateOnStart<RateLimitSettings>()
            .Bind(builder.Configuration.GetSection(RateLimitSettings.SectionKey))
            .ValidateDataAnnotations();

        builder.Services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<RateLimitSettings>>().Value;

            return new ConcurrencyLimiter(new ConcurrencyLimiterOptions
            {
                PermitLimit = settings.MaxConcurrentRequests, QueueLimit = 0
            });
        });
        builder.Services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<RateLimitSettings>>().Value;

            return PartitionedRateLimiter.Create<IPAddress, IPAddress>(address =>
                RateLimitPartition.GetConcurrencyLimiter(address, _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = settings.MaxConcurrentRequestsPerClient, QueueLimit = 0
                }));
        });
        builder.Services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<RateLimitSettings>>().Value;

            return PartitionedRateLimiter.Create<Client, Client>(client =>
                RateLimitPartition.GetTokenBucketLimiter(client, key => key.SignIn
                    ? Bucket(settings.SignInBurst, settings.SignInsPerSecond)
                    : Bucket(settings.RequestBurst, settings.RequestsPerSecond)));
        });

        builder.Services.AddRateLimiter();
        builder.Services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitSettings>>((options, config) =>
        {
            var settings = config.Value;

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (rejection, _) => new ValueTask(RejectAsync(rejection.HttpContext, rejection.Lease));
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, Caller>(context =>
            {
                var expensive = context.GetEndpoint()?.Metadata.GetMetadata<ExpensiveRequest>() is not null;
                var method = context.Request.Method;

                if (!expensive && (HttpMethods.IsGet(method) || HttpMethods.IsHead(method)
                                                             || HttpMethods.IsOptions(method)))
                    return RateLimitPartition.GetNoLimiter(default(Caller));

                var caller = context.User.Identity?.IsAuthenticated == true && context.User.GetPlayerId() is { } player
                    ? new Caller(player, null, expensive)
                    : new Caller(null, ClientAddress(context), expensive);

                return RateLimitPartition.GetTokenBucketLimiter(caller, key => key.Expensive
                    ? Bucket(settings.ExpensiveBurst, settings.ExpensivePerSecond)
                    : Bucket(settings.WriteBurst, settings.WritesPerSecond));
            });
        });

        return builder;
    }

    public static RouteGroupBuilder WithSignInLimit(this RouteGroupBuilder group)
        => group.WithMetadata(new SignIn());

    public static RouteHandlerBuilder WithExpensiveRequestLimit(this RouteHandlerBuilder route)
        => route.WithMetadata(new ExpensiveRequest());

    // Session and bot authentication can themselves read the database. Bound that work before resolving players.
    public static IApplicationBuilder UseClientRateLimits(this IApplicationBuilder app)
    {
        var clients = app.ApplicationServices.GetRequiredService<PartitionedRateLimiter<Client>>();
        var connections = app.ApplicationServices.GetRequiredService<PartitionedRateLimiter<IPAddress>>();
        var concurrency = app.ApplicationServices.GetRequiredService<ConcurrencyLimiter>();

        return app.Use(async (context, next) =>
        {
            var address = ClientAddress(context);
            // The remote authentication handler consumes the provider callback before endpoint dispatch.
            var signIn = context.GetEndpoint()?.Metadata.GetMetadata<SignIn>() is not null
                         || context.Request.Path.Equals(CubeCommunityDefaults.CallbackPath);
            using var client = clients.AttemptAcquire(new Client(address, signIn));

            if (!client.IsAcquired)
            {
                await RejectAsync(context, client);
                return;
            }

            using var perClient = connections.AttemptAcquire(address);

            if (!perClient.IsAcquired)
            {
                await RejectAsync(context, perClient);
                return;
            }

            using var slot = concurrency.AttemptAcquire();

            if (!slot.IsAcquired)
            {
                await RejectAsync(context, slot);
                return;
            }

            await next(context);
        });
    }

    private static TokenBucketRateLimiterOptions Bucket(int burst, int perSecond) => new()
    {
        TokenLimit = burst,
        TokensPerPeriod = perSecond,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        QueueLimit = 0
    };

    private static IPAddress ClientAddress(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress ?? IPAddress.None;

        if (address.IsIPv4MappedToIPv6) return address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetwork) return address;

        // Rotating the interface identifier on one IPv6 network should not create fresh buckets.
        Span<byte> bytes = stackalloc byte[16];

        address.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();

        return new IPAddress(bytes);
    }

    private static Task RejectAsync(HttpContext context, RateLimitLease lease)
    {
        var seconds = lease.TryGetMetadata(MetadataName.RetryAfter, out var retry)
            ? Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds))
            : 1;

        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers.CacheControl = "no-store";

        return TypedResults.Problem(
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "Too many requests",
            detail: "Wait for the interval in Retry-After before trying again.",
            extensions: new Dictionary<string, object?> { ["code"] = "rate_limit", ["retryAfterSeconds"] = seconds }
        ).ExecuteAsync(context);
    }
}