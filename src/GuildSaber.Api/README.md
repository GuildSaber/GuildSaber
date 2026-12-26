# GuildSaber.Api

The project is the Heart of GuildSaber, I will surely update this file with more information regarding the arctitecture
and design decisions. But for now, you can find the API documentation in the next section.

## Public Access

- API (Dev): https://api-dev.guildsaber.com
- API Documentation: OpenAPI/Scalar documentation available at the API URL

The mod uses `GET /players/lookup/platform/{id}` to resolve a Steam, Meta PC, BeatLeader Native or
ScoreSaber Native ID. Release the updated mod with this API.

## Managing a guild

Guild leaders and managers can edit contexts and create points. They can define achievements before setting
up points. A pass starts counting once a context has a point and the score qualifies for it.

### Editing and deleting a context

Use `PUT /guilds/{guildId}/contexts/{contextId}` with a `name` (up to 64 characters) and an optional
`description` (up to 128). Omitting the description or sending null clears it. These fields stay local during sync.

1. Show the name, blockers and counts from `GET /guilds/{guildId}/contexts/{contextId}/deletion-preview`.
2. Keep the default context. Disable sync before deleting either side of a link.
3. Ask the leader to type the exact current name into an empty field. Send the URL-encoded input in
   `DELETE /guilds/{guildId}/contexts/{contextId}?confirmName=...`. Never auto-fill it from the preview.
4. On 409, check `code` for `default_context`, `context_sync_active` or `context_name_mismatch`. Refresh the
   preview before requesting a fresh confirmation. An active sync conflict includes the source and target
   context IDs under `sync`. A 204 means deletion is complete.

Deletion permanently removes local memberships, rankings, categories, proposal history, achievements and progress.
Guild memberships, raw plays, point definitions and other contexts survive. Use the separate
`DELETE /guilds/{guildId}/contexts/{contextId}/rankings` operation to keep the context and its history.

### Creating a point

Send `POST /guilds/{guildId}/points` with `info` (name of 2–6 characters and description of 1–256),
`curveSettings` (the same body as the point's curve settings update) and `contextIds` (one or more distinct
contexts in this guild). Names are unique within the guild ignoring case. Duplicate names return 409.
Points start with 0.95 weighting and zero modifier adjustments. Later context creation inherits the default
context's points.

The 201 response includes the point and its `Location`. Read it at `GET /guilds/{guildId}/points/{pointId}`.
Use each context's `pointIds` and `categoryIds` for the full selection. Changes to a point's settings apply
to every context using it. Create a separate point to try a different curve in one context.

Use `PUT /guilds/{guildId}/points/{pointId}/contexts/{contextId}` to add an existing point to another
context, including a point left unattached by a deletion. A new attachment queues a refresh of existing
plays and member progress only in that context. Repeating the request returns 204 without duplicating
the work. If the API restarts during a refresh, saving the point's settings again queues recalculation.

For the player's ordered mix of lines and achievements, see the
[achievement profile contract](../../docs/agents/achievement-api.md).

## Rate limits and Dokploy

Route the Dokploy domain to the `api` service on its internal `API_PORT`. The Compose stack uses the
[Dokploy network](https://docs.dokploy.com/docs/core/docker-compose/domains) and does not publish an API host
port. PostgreSQL binds `DB_HOST_PORT` to loopback by default. For direct access from another machine,
set `DB_HOST_IP` to the host's private address and restrict the allowed sources at the firewall.
Container connections still use `postgres:5432`.

When running the Compose stack behind one reverse proxy, set `REVERSEPROXY_TRUSTEDPROXIES` in Dokploy to the
immediate proxy's IP as seen by the API. A comma-separated list also accepts dedicated private subnets.
Trust only the proxy, keep the API port private and configure the proxy to set the client address and scheme.
Avoid trusting a Docker network shared with unrelated apps. The API reads one hop of `X-Forwarded-For` and
`X-Forwarded-Proto` from trusted peers. See [ASP.NET Core proxy configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer).

Leave the setting blank for direct connections. With a blank setting behind a proxy, visitors share its limits
and HTTPS redirects can use the wrong scheme. The old `ASPNETCORE_FORWARDEDHEADERS_ENABLED` flag is ignored.
Outside Compose, use `ReverseProxy__TrustedProxies` in the API environment.

### Cloudflare in front of Traefik

Keep Traefik as the only trusted hop. Check its address on the API's Docker network when recreating the
proxy or network. [Cloudflare shares its edge addresses across customers](https://developers.cloudflare.com/fundamentals/reference/http-headers/).
GuildSaber uses a [private request header](https://developers.cloudflare.com/fundamentals/security/protect-your-origin-server/)
to authenticate the visitor address for rate limiting.

1. Set `REVERSEPROXY_CLOUDFLAREORIGINSECRET` in the service's Dokploy environment to 32 random bytes encoded
   as 64 hex characters. Use a different secret per environment. Outside Compose, use
   `ReverseProxy__CloudflareOriginSecret`. Leave it blank to disable Cloudflare support.
2. Deploy the API with both settings before sending the secret. Every instance must strip
   `X-GuildSaber-Origin`. Keep that header out of proxy logs and disable the rule before rolling back.
3. Use [Full (strict)](https://developers.cloudflare.com/ssl/origin-configuration/ssl-modes/full-strict/)
   with a valid origin certificate and redirect HTTP to HTTPS at Cloudflare. Create a
   [request header transform rule](https://developers.cloudflare.com/rules/transform/request-header-modification/create-dashboard/)
   using **Set static** to overwrite `X-GuildSaber-Origin` with the secret. Restrict it to HTTPS and the exact
   hosts served by this API. For example, when both development hosts route exclusively to this service, use

   ```text
   ssl and cf.edge.server_port eq 443 and http.host in {"api-dev.guildsaber.com" "dev.guildsaber.com"}
   ```

For HTTPS requests through a trusted proxy with a matching secret and a single valid `CF-Connecting-IP`,
the API uses the visitor address. Other requests keep the normal one-hop behavior. If the rule is missing
or the secret differs, visitors can share a Cloudflare edge's limits. Direct requests still work, so use
separate origin access controls to require Cloudflare.

### Request budgets

The API groups addresses by IPv4 or IPv6 /64. Each address may have 48 outstanding requests, including
queued reads. Each instance runs at most 128 requests at a time. Both limits apply before authentication.

Common mod and website GETs marked with `WithPlayerReadQueue()` share 96 slots, including both player
and context-wide ranked score lists. This leaves room for edits and sign-ins. Up to 10,000 more requests
can wait in arrival order for up to 20 seconds. Waiting callers hold an address slot and consume their
normal request budget. They do not hold a process slot or a database connection. Disconnecting cancels
the wait. Excess requests and expired waits receive HTTP 429. Unmarked routes still reject immediately
when the process is full.

Achievement playlist downloads have a separate queue across all achievements, callers and filters.
Up to 16 downloads can run at once per instance, enough for two Discord batches. Another 128 can wait
for up to 20 seconds. They still count toward the address and process limits like other reads.
This keeps a slow playlist or cover download from filling every process slot. A long archive can
continue as slots reopen without consuming the costly-operation budget.

Each of the following buckets starts full and replenishes once per second up to its burst size.

| Budget | Shared by | Burst | Added per second | Keys under `RateLimits` |
| --- | --- | ---: | ---: | --- |
| General traffic before authentication | Address | 180 | 20 | `RequestBurst`, `RequestsPerSecond` |
| Sign-in, linking and callbacks, separate from general traffic | Address | 30 | 2 | `SignInBurst`, `SignInsPerSecond` |
| Ordinary writes | Player or fallback address | 60 | 10 | `WriteBurst`, `WritesPerSecond` |
| Costly operations such as uploads, provider lookups, achievement definition writes, point creation and sync | Player or fallback address | 15 | 1 | `ExpensiveBurst`, `ExpensivePerSecond` |

Use positive integers in API configuration, for example `RateLimits__WritesPerSecond=10`.
With Compose, add any overrides to the `api` service's `environment` block.
The concurrency keys are `MaxConcurrentRequestsPerClient`, `MaxConcurrentRequests` and
`MaxConcurrentPlayerReads` and `MaxConcurrentPlaylistReads`. Both read limits are capped at the process
limit. Set `MaxQueuedPlayerReads` or `MaxQueuedPlaylistReads` to zero to disable waiting for that group.
A larger queue needs more memory and proxy capacity.
These [limits](https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit) are local to each process
and reset on restart. Keep traffic filtering at the proxy or upstream for distributed attacks.

On HTTP 429 with `code` equal to `rate_limit`, wait at least the `Retry-After` delay in seconds.
Pace individual map curve updates within the ordinary write budget. For 10,000 updates with one player,
allow about 17 minutes at the default sustained rate, plus any time needed for background work.

### Mod, Discord and caching

The mod loads up to eight guilds at once. The Discord playlist command uses the same limit for archive
downloads. When the C# client creates its own HTTP client, it retries a throttled API GET once if
`Retry-After` gives a delay of one to five seconds. Callers supplying their own HTTP client manage retries
themselves. Map lookup failures leave the mod's song cache empty so the next selection can try again.

Rate limits apply before the [output cache](https://learn.microsoft.com/en-us/aspnet/core/performance/caching/output?view=aspnetcore-11.0).
Anonymous guild lists, guild details, extended guild details, ranked map lists and leaderboards can be
up to three seconds old. The cache keeps the full URL and origin separate. Searches, pages after the
first, repeated parameters, long queries and requests with cookies, authorization or `Cache-Control` bypass
it. The Discord bot requests fresh data when rebuilding its local caches. Use `Cache-Control: no-cache`
when a public read must immediately reflect a write.

Scores for a player, progress, profiles and playlist responses stay out of the shared output cache.
After checking achievement visibility, the API can reuse an encoded playlist cover for one minute or a
missing-cover result for ten seconds. A successful upload clears that entry on the handling instance.
If the CDN fails, the playlist can still download without its image.

See the [3,000-player spike tests](../../docs/agents/research/api-player-bursts.md) for timing, workload
and limits, and the [earlier mod review](../../docs/agents/research/api-rate-limits.md) for client behavior.

## Scheduled jobs

`AddCronJob<TJob>` registers a typed job with a six-field Cronos expression that includes
seconds. The legacy map import runs daily at 05:00 and the confirmation import at 10:00
in the host's local timezone. Pass a `TimeZoneInfo` when registering a job to use another timezone.

One hosted scheduler waits until the next occurrence and sends due jobs to the existing
serial heavy queue. Each execution resolves its job in a fresh asynchronous DI scope and
receives the worker's cancellation token. A job that is queued or running skips further
occurrences until it finishes. Failures are logged and leave future occurrences scheduled.

Scheduling is in memory. Startup waits for the next future occurrence, and a delayed wakeup
queues one execution per due job rather than replaying every missed occurrence. Queued work
does not survive a restart. Multiple API instances would each schedule their own executions,
so run a single API instance until distributed coordination is added.

## Getting Started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0)
- [Docker](https://www.docker.com/products/docker-desktop)
- [JetBrains Rider](https://www.jetbrains.com/rider/) (recommended) or Visual Studio 2026+

### Why Aspire?

I've opted for **Aspire** because it makes it easy to manage and orchestrate the whole stack of services. You need a
database? Here is one. You need to make sure the Bot only starts when the Api is ready? Sure.

Integrating it into the pipeline wasn't that easy, but it was worth it in the end. I hope you guys will like how easy it
is to get started developing on GuildSaber thanks to Aspire.

### Make the Configuration

Before starting the application, you need to make sure you have your configuration file ready. One way to do it is copy
the [`appsettings.json`](appsettings.json) file into an `appsettings.Development.json`
and fill in your own values. This file is ignored by Git. Use development credentials for your local environment.

For storage, fill in `S3Settings` with the R2 endpoint, bucket name, access key ID, and secret access key.
Aspire reads the API's local settings unless you supply AppHost parameters named `S3Settings-Endpoint`,
`S3Settings-BucketName`, `S3Settings-AccessKeyId`, or `S3Settings-SecretAccessKey`.
Store parameter values under `Parameters` in AppHost user secrets.

### Start the Application

You should be able to run the AppHost project, which should also automatically attach your debugger to all the services.
Pretty neat eh?

In case you need to populate the database with some data, you might wanna have a look at the Debug endpoint of this API.

### Sign in with Cube Community

Run the AppHost in Development, then open [the website](http://localhost:5044/auth) or use
[the API login](http://localhost:5042/auth/login/cc) for Scalar. Link BeatLeader or ScoreSaber on
[Cube Community](https://cube.community/settings/linking) first. The public development client uses PKCE and requires
the exact callback `http://localhost:5042/signin-cc`. Aspire supplies the client ID. No local OAuth secret is needed.
Only loopback origins are automatically trusted with local HTTP enabled. Add any other trusted website origin
explicitly to `AuthSettings:Redirect:AllowedOriginUrls`.

For the hosted API, configure `AuthSettings:CubeCommunity:ClientId` and `AuthSettings:CubeCommunity:ClientSecret`
using the confidential web client with `client_secret_post` and PKCE. The callback uses the HTTPS host from
`LinkSettings:ApiBaseUri` with `/signin-cc`. Register this exact address for each deployment. Production uses
`https://api.guildsaber.com/signin-cc`. Keep the secret on the server. Set
`AuthSettings:CubeCommunity:AllowRegistration` to `false` to pause new players while allowing existing players to sign in.
In Docker Compose, use `AUTHSETTINGS_CUBECOMMUNITY_ALLOWREGISTRATION=false`.

Start with fresh server and Discord bot databases. The [migrator](../GuildSaber.Database/README.md)
applies each context's initial migration. Reusing the bot's `/flex` history after a server reset can
attach old snapshots to another player when IDs are reused.

Every player receives a unique `CubeCommunityId` on first sign-in. See the [identity decision](../../docs/adr/0007-bind-players-to-cube-community.md).
