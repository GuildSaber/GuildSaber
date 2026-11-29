# GuildSaber.Api

The project is the Heart of GuildSaber, I will surely update this file with more information regarding the arctitecture
and design decisions. But for now, you can find the API documentation in the next section.

## Public Access

- API (Dev): https://api-dev.guildsaber.com
- API Documentation: OpenAPI/Scalar documentation available at the API URL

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

The refactor's migration history creates only application tables on a fresh database.
Reusing a database with already applied migrations does not remove obsolete scheduler tables.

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

A basic authentication flow is mostly about going to /auth/login/beatleader, then copying the token you get and use it
in the scalar client.

You might also need to add the following URLs to your oauth2 client configuration for both Discord and BeatLeader
respectively:
http://localhost:5042/signin-discord
http://localhost:5042/signin-beatleader
