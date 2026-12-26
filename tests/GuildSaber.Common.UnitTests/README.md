# Tests

Run the API feature tests from the repository root:

```bash
dotnet run --project tests/GuildSaber.Common.UnitTests -- \
  --treenode-filter '/*/GuildSaber.Common.UnitTests.Features.*/*/*' \
  --maximum-parallel-tests 8
```

PostgreSQL tests are opt-in. Enable them with Docker running:

```bash
GUILDSABER_TEST_CONTAINERS=true \
  dotnet run --project tests/GuildSaber.Common.UnitTests -- \
  --treenode-filter '/*/GuildSaber.Common.UnitTests.Features.*/*/*' \
  --maximum-parallel-tests 8
```

In Rider, add `GUILDSABER_TEST_CONTAINERS=true` to the test configuration's environment variables.

[Testcontainers](https://dotnet.testcontainers.org/modules/postgres/) starts one PostgreSQL 19.0 container
when the first database test needs it and removes it at the end of the test session. Each test creates
and deletes its own database. Running only tests that do not need PostgreSQL never starts a container.
Container startup failures fail the enabled database tests.

Set `GUILDSABER_TEST_POSTGRES` to an existing isolated server's connection string to use it instead.
That setting takes precedence over Testcontainers. The server must allow creating and deleting test databases.

The `Services` tests call external APIs and are outside the feature-test filter above.

For simultaneous history imports, see the [concurrent benchmark and results](../../docs/agents/research/score-concurrency.md#reproduce). The test supports inline ranks, a background worker, and a single refresh after all imports finish. The optional five-million-play seed and storage comparisons run only in the test's disposable database.
