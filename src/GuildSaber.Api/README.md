# GuildSaber.Api

The project is the Heart of GuildSaber, I will surely update this file with more information regarding the arctitecture
and design decisions. But for now, you can find the API documentation in the next section.

## Public Access

- API (Dev): https://api-dev.guildsaber.com
- API Documentation: OpenAPI/Scalar documentation available at the API URL

The mod uses `GET /players/lookup/platform/{id}` to resolve a Steam, Meta PC, BeatLeader Native or
ScoreSaber Native ID. Release the updated mod with this API.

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
