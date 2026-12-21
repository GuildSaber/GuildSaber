using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace GuildSaber.Common.UnitTests.Utils;

internal static class PostgresTestServer
{
    private static readonly Lazy<Task<PostgreSqlContainer>> _container = new(StartAsync);

    public static async Task<string> GetConnectionStringAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("GUILDSABER_TEST_POSTGRES");

        if (!string.IsNullOrWhiteSpace(connectionString))
            return connectionString;

        Skip.Unless(bool.TryParse(Environment.GetEnvironmentVariable("GUILDSABER_TEST_CONTAINERS"), out var enabled)
                    && enabled,
            "Set GUILDSABER_TEST_CONTAINERS=true to run PostgreSQL tests with Docker, "
            + "or set GUILDSABER_TEST_POSTGRES to an isolated PostgreSQL server.");

        return (await _container.Value).GetConnectionString();
    }

    public static async Task WaitForBlockedCommandAsync(DbContext db, Task command, CancellationToken token)
    {
        const string waiting = """
                               SELECT EXISTS (
                                   SELECT 1 FROM pg_locks
                                   WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))
                               ) AS "Value"
                               """;

        while (!command.IsCompleted && !await db.Database.SqlQueryRaw<bool>(waiting).SingleAsync(token))
            await Task.Delay(25, token);
    }

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        var container = new PostgreSqlBuilder("postgres:19.0").Build();

        try
        {
            await container.StartAsync();

            return container;
        }
        catch
        {
            await container.DisposeAsync();

            throw;
        }
    }

    [After(TestSession)]
    public static async Task DisposeAsync()
    {
        if (!_container.IsValueCreated)
            return;

        var initialization = _container.Value;

        if (initialization.IsCompletedSuccessfully)
            await (await initialization).DisposeAsync();
    }
}