# Coding standards

Put `CancellationToken` last in C# parameter lists, after optional filters, pagination, and sorting. Use `CancellationToken token = default` when it follows optional parameters. Match the required signature for overrides and interface implementations.

## API

### Strong types and parsing

- Use the domain's strong IDs in entity keys, queries, service signatures, and API contracts. Reuse existing types such as `ContextId` and `RankedMapId`, and keep primitive conversions at boundaries that require the underlying value. See [`ContextId`](src/GuildSaber.Common/StrongTypes/ContextId.cs) and the [ranked-map endpoints](src/GuildSaber.Api/Features/RankedMaps/Http/Endpoints.cs).
- Give values with domain-specific units or intrinsic constraints a strong type. Parse raw input at the boundary with the type's `TryParse` or `TryCreate`, then pass the resulting type through the operation. Reuse the same construction rules in JSON converters. Reserve `CreateUnsafe` for values whose invariants are already established, such as materialization from constrained storage. See [`Xp`](src/GuildSaber.Common/StrongTypes/Xp.cs) and [`MaxScore`](src/GuildSaber.Common/StrongTypes/MaxScore.cs).
- Keep rules that depend on other data in the owning operation. For example, `ContextId` parses an identifier, and the operation checks that the context exists and owns the resource being accessed.

### Style and cleanup

- Use the nearest comparable feature to understand the code's ownership and flow. Follow established conventions for structure and style.
- Group related local declarations together. Leave a blank line between the last declaration and the next statement, including a guard, loop or return.
- Use the repository's [EditorConfig](.editorconfig) and [Rider settings](GuildSaber.slnx.DotSettings). Run the maintainer's Rider **Full Cleanup** profile on changed C# files. Match the established parameter wrapping, spacing, and query layout where the profile leaves a choice. Report when the profile is unavailable.

### Feature layout

- Put the endpoint under the feature that owns the resource. Extend `Endpoints.cs`, `Requests.cs`, `Responses.cs`, and `Mappers.cs` in its `Http` folder as needed. Use file-scoped namespaces that follow the feature layout. Keep a subresource with its parent feature, as with `Guilds/Achievements` and its playlists.
- Keep a simple scoped query or write in the handler when it reads clearly there. Extract a service for shared operations or business rules, and a pipeline for reusable multi-step processing. Use primary constructors for injected dependencies in those classes. A single service can sit at the feature root. Add folders such as `Services`, `Pipelines`, and `Settings` when they group related files.
- Put service registrations in the owning feature's `Installer.cs` and call its `Add…Feature` extension from startup. Endpoints implement `IEndpoints` with a public static `MapEndpoints` method and are discovered by the existing assembly scan. See the [guild installer](src/GuildSaber.Api/Features/Guilds/Installer.cs), [startup](src/GuildSaber.Api/Program.cs), and [endpoint discovery](src/GuildSaber.Api/Extensions/EndpointsExtensions.cs).

### Endpoints and contracts

- Keep routes together at the top of the endpoint class and map them to named static handlers. Group by resource and scope with `MapGroup` and `WithTag`. Give each operation a stable `WithName`, a short summary, and a description when callers need to know behavior such as defaults, side effects, or conflicts.
- Match the HTTP method and status to the resource operation. Return `201 Created` with a resource location for creation, `204 No Content` for a successful deletion with an empty body, and `409 Conflict` with typed dependency details when existing references block deletion.
- Put DTOs in the feature's static request and response classes, such as `RankedMapRequests` and `RankedMapResponses`. Import those groups with file-local `using static` when their nested types are used throughout the handler file. Alias a colliding database type, such as `ServerRankedMap`. Reuse the API's existing global imports for strong IDs, binding attributes, and `Result` factories. See the [ranked-map endpoints](src/GuildSaber.Api/Features/RankedMaps/Http/Endpoints.cs) and [global imports](src/GuildSaber.Api/GlobalUsings.cs).
- Bind route and body values to their domain types. Use nullable types for optional input, and let ASP.NET check request shape and declared limits such as text lengths.
- Preserve domain groups in contracts when the group gives a field its meaning. Use named types for those groups in requests and responses so JSON and OpenAPI carry the same context, as with `discordBindings.roleId`. See the [achievement requests](src/GuildSaber.Api/Features/Guilds/Achievements/Http/Requests.cs).
- Put the resource ID and its scope IDs at the top of the type. Keep IDs that qualify another field with that field. Use the same field layout across views of a resource, with display metadata grouped under `Info` where the domain already groups it. See the [achievement responses](src/GuildSaber.Api/Features/Guilds/Achievements/Http/Responses.cs).
- Use `TypedResults` and a `Results<…>` union where the handler has a small, fixed set of responses. Return the shared Problem Details shape for errors that need detail, and `ValidationProblem` for field errors. Document responses through endpoint metadata when the return type cannot describe them. Preserve existing problem codes and fields consumed by clients. See the [achievement endpoints](src/GuildSaber.Api/Features/Guilds/Achievements/Http/Endpoints.cs).
- Use C# closed records for a fixed family of request or response variants. Use `JsonPolymorphic` and `JsonDerivedType` for an explicit `type` discriminator and stable wire names. See the [achievement requests](src/GuildSaber.Api/Features/Guilds/Achievements/Http/Requests.cs).

### Authorization

- Declare access on the route with `RequireAuthorization`, `RequireManager`, `RequireGuildPermission`, or `RequireAnyGuildPermission` as appropriate. Guild policies resolve scope from the `guildId` or `contextId` route value and already handle manager access. Use `WithOptionalAuthentication` for anonymous reads that also depend on the caller's identity. See the [authorization extensions](src/GuildSaber.Api/Features/Auth/Authorization/AuthorizationExtensions.cs).
- Bind the target resource to the same guild or context in the query. Services still enforce domain rules such as proposal ownership and valid state transitions. Keep caller permission checks at the HTTP boundary. Use distinct routes when operations require distinct permissions, as with [community and ranking-team votes](src/GuildSaber.Api/Features/MapRequests/Http/Endpoints.cs).

### Queries and mapping

- Prefer a vertical layout for LINQ chains. Put the source on the first line and each operator, including the terminal call, on its own indented line. Short queries with a single operator can stay inline. See [player lookups](src/GuildSaber.Api/Features/Players/PlayerQueries.cs).
- Compose scope, filters, and ordering on `IQueryable`, then project to the response before materializing. Put DTO projections in `Mappers.cs`. Pass the expression directly to `Select` for query-only mappings. Use an `[Expandable]` mapper when callers need both query and in-memory mapping, and back both with the same expression. Compose shared subprojections with `.Invoke(...)` or an expandable `.Map()` call. See the [ranked-map mappers](src/GuildSaber.Api/Features/RankedMaps/Http/Mappers.cs).
- The API configures LINQKit's `WithExpressionExpanding()` and no-tracking reads on `ServerDbContext`. Verify new or changed projections with those defaults. Inspect the generated SQL for scope, filters, and selected columns. Check the executed statements for split queries. See the [database setup](src/GuildSaber.Api/Setup/Database.cs) and [mapper tests](tests/GuildSaber.Common.UnitTests/Features/RankedMaps/RankedMapMapperTests.cs).
- Project only the fields the caller needs. Use `ServerDbContext`'s named sets and its default no-tracking behavior for reads. Opt into tracking for entities you will mutate and save. Use set-based updates and deletes when the operation only needs the database change and affected row count. Where raw SQL is needed, parameterize values and use `nameof` for mapped identifiers where they match the SQL names. See the [rank update pipeline](src/GuildSaber.Api/Features/RankedScores/Pipelines/RankedScoreUpdateRankPipeline.cs).
- Keep captured array membership in EF expressions on the enumerable `Contains` overload where span overload resolution can change the expression. The category filter casts to `IEnumerable<int>` for this reason. See the [ranked-map filters](src/GuildSaber.Api/Features/RankedMaps/Http/Endpoints.cs).
- For paginated reads, use a query-bound `Filters` record struct with named `FromQuery` properties and bind it with `[AsParameters]`. Use the feature's sorter enum, `EOrder`, bounded page-size validation, stable tie-breaking, and `ToPagedListAsync`. Apply filters, sort, and project before paging. Mirror the filters and `PaginatedRequestOptions<TSorter>` in the C# client. See the [leaderboard endpoints](src/GuildSaber.Api/Features/Leaderboards/Http/Endpoints.cs) and [client](clients/GuildSaber.CSharpClient/Routes/Leaderboards/LeaderboardClient.cs).
- For potentially large reads, preserve streaming when the loop can consume rows directly. Use bounded keyset pages when retry buffering or nested commands on the same context would make a full read unbounded or keep a reader open. Materialize for a reason such as a bounded response, indexing, or repeat access. See [map recalculation](src/GuildSaber.Api/Features/Scores/Pipelines/ScoreAddOrUpdatePipeline.cs).

### Services and side effects

- Keep straightforward logic in the existing flow. Inline single-use values when the expression stays readable. Use a local to clarify intent or reuse a value. Extract a helper when it shares behavior or names a domain rule that would be harder to read inline.
- Prefer expression-bodied members for one query, switch, or result pipeline. Use a block for a meaningful guard, multiple effects, or a transaction. For an awaited result you need to unpack, use `if (!(await operation).TryGetValue(out var value, out var error))`. See the [song lookup service](src/GuildSaber.Api/Features/MapRequests/Services/LookupService.cs) and [category writes](src/GuildSaber.Api/Features/Guilds/Contexts/Categories/Http/Endpoints.cs).
- Use the existing CSharpFunctionalExtensions `Result` and `UnitResult` patterns for expected failures. Use a closed record hierarchy when callers need to distinguish domain outcomes. Carry strong IDs and any dependency details in the appropriate variant, then map it to a typed HTTP response at the endpoint. Let shared exception handling deal with unexpected failures. See [achievement deletion](src/GuildSaber.Api/Features/Guilds/Achievements/Services/AchievementService.cs).
- Convert expected upstream failures to the existing result type at the external call and handle the result in the caller's existing flow. Propagate caller cancellation. See the [ScoreSaber leaderboard client](src/GuildSaber.Common/Services/ScoreSaber/ScoreSaberApi.cs) and [ranked-map score import](src/GuildSaber.Api/Features/RankedMaps/Pipelines/AddRankedMapPipeline.cs).
- Pass state to APIs that offer a stateful overload, such as EF's execution strategy, and use a static callback there. Pass `CancellationToken token` through async operations that support it. Use explicit transactions when several writes or a state-dependent read and write must be atomic. Run retryable transactions through the configured strategy and follow the [existing map score lock convention](docs/adr/0003-lock-ranked-score-writes-by-map.md) where it applies. See [proposal review](src/GuildSaber.Api/Features/MapRequests/Services/ReviewService.cs).
- Queue dependent work after a successful save or commit. Give queued work its own async scope and use the worker's cancellation token. Follow the existing queue's behavior when a job already runs on that queue. See the [achievement service](src/GuildSaber.Api/Features/Guilds/Achievements/Services/AchievementService.cs) and [point curve service](src/GuildSaber.Api/Features/PointCurves/PointCurveService.cs).

### OpenAPI and client changes

- Put public parameter semantics in the contract. Use XML `<param>` docs on positional request records and query options, including default behavior and the meaning of null or omitted values. Verify that flattened `[AsParameters]` descriptions appear in generated OpenAPI. See [ranked-map filters](src/GuildSaber.Api/Features/RankedMaps/Http/Requests.cs) and [submission options](src/GuildSaber.Api/Features/MapRequests/Http/Requests.cs).
- When a new strong type crosses the HTTP boundary, verify its route binding or JSON conversion and register the OpenAPI schema mapping where needed. Build the API to generate and copy the spec, then regenerate and update the website client when it consumes the changed contract. Update the corresponding C# contracts and client methods where applicable. See the [type mappings](src/GuildSaber.Api/Transformers/OpenApiTypeMappings.cs), [OpenAPI build target](src/GuildSaber.Api/GuildSaber.Api.csproj), and [website generator](src/GuildSaber.Website/openapi-ts.config.ts).

### Starting points

| Change | Working example |
| --- | --- |
| Add a read by ID | [Score statistics](src/GuildSaber.Api/Features/Scores/Http/Endpoints.cs) |
| Add a filtered, paginated list | [Ranked maps](src/GuildSaber.Api/Features/RankedMaps/Http/Endpoints.cs) |
| Add a scoped write with a service | [Achievement endpoints](src/GuildSaber.Api/Features/Guilds/Achievements/Http/Endpoints.cs) and [service](src/GuildSaber.Api/Features/Guilds/Achievements/Services/AchievementService.cs) |
| Add a multipart upload | [Category logo](src/GuildSaber.Api/Features/Guilds/Contexts/Categories/Http/Endpoints.cs) |
| Verify behavior that depends on PostgreSQL translation or API scope | [Map-request API tests](tests/GuildSaber.Common.UnitTests/Features/MapRequests/MapRequestApiTests.cs) |

## GuildSaber.Mod

### C# style

- Use expression-bodied members for a single projection, delegation, or switch expression. Use a block for guards and ordered effects. Inline a one-use value when the call reads clearly. Introduce a local or helper when it names a meaningful decision or shares work.
- Put wrapped `&&` and `||` at the beginning of the continuation line. Keep related statements together and use a blank line between a guard and the work that follows. Run the maintainer’s Rider **Full Cleanup** profile on the changed C# files.
- Carry the shared domain types through state and events. For example, parse a song hash with `SongHash.TryParse` where it enters the mod, and keep `GuildId` and `ContextId` distinct through selection and refresh.

### Injection and state

- Register dependencies in the owning feature’s Zenject installer. Use primary-constructor parameters directly in ordinary managers and services. Follow the existing `[Inject]` field pattern for Unity-created view controllers. [Player card installer](src/GuildSaber.Mod/Features/PlayerCard/Installer.cs) and [view](src/GuildSaber.Mod/Features/PlayerCard/UI/PlayerCardView.cs).
- Let the manager own transitions. Model mutually exclusive states as an abstract record with sealed variants. Give `Ready` the snapshot it requires and give recoverable failures a path back through the same load operation. Views render the supplied state and send typed actions to the manager. Keep card-specific display and unlock rules in the mod. [Runtime state](src/GuildSaber.Mod/Features/GuildSaber/Runtime/GuildSaberRuntimeState.cs) and [player card manager](src/GuildSaber.Mod/Features/PlayerCard/Manager.cs).
- Pair event subscriptions in `Initialize` with removal in `Dispose`. When a view can subscribe after a selection has already resolved, subscribe and then read the owner’s current state. Keep that access internal when only the mod needs it. Preserve the signature and firing conditions of events exposed to other mods. [Play button requirements](src/GuildSaber.Mod/Features/MenuTweaks/PlayButtonRequirements/PlayButtonRequirements.cs) and [ranked map manager](src/GuildSaber.Mod/Features/RankedMap/RankedMapManager.cs).

### Unity runtime

- Publish UI state and touch Unity objects on the main thread. After an asynchronous lookup, check that the request still belongs to the active selection or refresh before applying it. A slow result must leave a newer selection intact, including after the user switches context or the manager is disposed. [GuildSaber runtime manager](src/GuildSaber.Mod/Features/GuildSaber/Runtime/GuildSaberManager.cs).
- Keep frequent updates small enough for headset play. Build XUI controls once and update the affected component when its value changes. A timer tick updates the timer text. A map selection updates the XP preview. Cache expensive game lookups and version-dependent reflection outside hot paths. [Player card view](src/GuildSaber.Mod/Features/PlayerCard/UI/PlayerCardView.cs) and [ranked map manager](src/GuildSaber.Mod/Features/RankedMap/RankedMapManager.cs).
