# Review of score ingestion, points and achievements

**26 December 2026** · Branch `feat/perf-attempt` · Base `5a392321` on `feature/backend-update-refactor`

**The review caught a write that could bypass the player ownership check.** After a leaderboard insert rolled back, Entity Framework could save that play during a later operation. The fix clears the tracked state on rollback. A regression test rejects the first write and verifies that fallback scoring leaves the rejected play out while ranking earlier plays.

**Keep inline ranks as the default.** With the new storage layout, the [concurrent benchmark](score-concurrency.md#can-we-keep-immediate-ranks-and-still-reduce-writes) took 43.44 s to finish across 10,000 maps with inline ranks and 49.66 s with the worker. On 200 shared maps the difference was only 0.12 s. Keeping ranks current also preserves fast reads for average position.

For measured times see [ingestion](score-ingestion.md), [rule edits](score-edits.md) and [five million plays](score-scale.md). Several checks ran concurrently during review, so the timings in those reports remain the basis for comparisons.

## Measured revisions

The measurements and review checks predate the consolidation of `feat/perf-attempt`. The original commit IDs below identify the builds used at each stage. They are preserved on the local branch `backup/perf-attempt-before-squash` and may be absent from other clones. The commands in these reports run the current fixtures without that branch. The small benchmarks also use a baseline from the consolidated history.

| Stage | Original commits |
| --- | --- |
| [Small ingestion benchmarks](score-ingestion.md) | Baseline `b082c9e0` with the fixture changes from `99264680` and `8710f9ad`. Updated build `9bf38912` included curve reranking retries. |
| [Rule edits](score-edits.md) | Baseline `b082c9e0` with the fixture changes from `99264680` and `f550d8ef`. Updated build `4a70684c` filtered curve candidates by membership before combining results. |
| [Five million plays](score-scale.md) | Points-only edits at `e6b96f16`. Rebuild through the curve burst at `120a6b01` with larger achievement query pages. Import and live comparisons included the member snapshot fix at `fc4974ee`. |
| [Concurrent imports](score-concurrency.md) | Original layout at `b80221ee`. Fresh load with fillfactor 50 at `2150577f`. |
| Final review | Started at `70a659c3`. Final application fixes at `d0786ae9` and test changes at `7a7b680d`. |

## Standards

The review covered the diff from the backend refactor, including the C# client, generated contract, database migrations, test fixtures and documentation. The references were the [API standards](../../../CODING_STANDARDS.md#api), [contribution guide](../../../CONTRIBUTING.md), [glossary](../../../GLOSSARY.md), [achievement guide](../achievement-api.md), [map locks](../../adr/0003-lock-ranked-score-writes-by-map.md) and [player binding](../../adr/0007-bind-players-to-cube-community.md).

### Documented rules

| Finding | Resolution |
| --- | --- |
| The map-lock decision said that only selected passes counted for achievements. That would exclude eligible plays from achievements. | Corrected the decision. Points and their pass counts use selected valid or accepted scores. An achievement can count a map once from any eligible play on an attached point. Neither calculation depends on stored rank. |
| Member refreshes loaded curve samples and modifier settings. Map rescoring also read unused map, difficulty and curve data. | Projected the IDs and weights that member totals need. Scoring now requests the fields used for eligibility, rewards and tie breaks. Checked the SQL that actually ran on PostgreSQL, including the queries for overrides. |
| The benchmark SQL hard-coded the difficulty ID column name and used other entities to name several columns. | Bound mapped names to their owners with `nameof`. Kept parameters for values and physical column names for flattened properties. |
| Clients could treat a deferred position as final. | Documented zero and stale ranks, selection and tie ordering. Regenerated the API and website specifications and checked the C# response descriptions. |
| Some new code grouped guards with declarations, wrapped operators inconsistently or compressed query chains. | Ran JetBrains Full Cleanup with repository settings, reviewed the diff and applied the written rules for declarations, expression bodies and vertical LINQ. Excluded generated migrations from formatting. |

### Review judgments

| Finding | Decision |
| --- | --- |
| The achievement edit benchmarks repeated setup and category lookup logic. | Shared helpers now run both fixture sizes. |
| Map, point, context and player identifiers travelled together through retry callbacks. | `MapScoreBatch` carries one scoring request through the transaction. |
| The BeatLeader matching window and repeated difficulty lists could drift between single and batched reads. | Reused the bounded timestamp window and computed each batch's distinct difficulties once. |
| `ImpactedContextsWithPoints` and `RankedContexts` looked interchangeable. | Preserved the existing return contract and documented which memberships require a player refresh and which have matching ranked maps. |
| Automatic cleanup expanded short projections and removed names from adjacent Boolean arguments. | Kept one-expression members and meaningful argument names where they clarify side effects. Avoided reformatting unrelated methods. |

## Spec

The regression tests cover [proposal imports and rollback](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ProposalScoring.cs), [history failures](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.HistoryFailure.cs), [curve recovery](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.CurveRecovery.cs) and [independent batches](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.BatchImport.cs).

| Requirement | Finding and outcome |
| --- | --- |
| Score ingestion | A failed raw insert could remain tracked and get saved outside the player lock during fallback scoring. The transaction now clears tracked state even on rollback. The test injects a one-time rejection and verifies that fallback cannot insert the rejected play. |
| Preserve valid plays in a history | The PostgreSQL driver rejected a ScoreSaber timestamp with a nonzero offset. BeatLeader matching could overflow at the minimum or maximum date. Normalized instants to UTC and kept the match window strictly below two seconds at both boundaries. |
| Ranked map criteria changes | Bad leaderboard data could leave stored plays unranked in the accepted context or its sync target. Both now finish local scoring when a provider fails. Invalid upstream timestamps are skipped and logged. Unexpected failures and cancellation still propagate. |
| Point totals | Six rewards of 120.3 produced 721.80005 instead of 721.8 with double accumulation. Restored a single-precision sum for unweighted rewards in descending order. An independent C# fold checks the stored totals. Mixed fractional rewards can round differently from a previously unordered sum. |
| Achievement progress and XP | A retry could miss a pass that the first attempt had committed. A second publication failure could also leave the fallback scores without member totals. Recovery now refreshes ranks, points and progress for committed passes and reports the failure. |
| Independent map edits | One persistent failure stopped later chunks of a 17-map import. The worker now finishes independent work and refreshes the importing player. The failure test checks all 16 unaffected maps. |
| Score-derived curves | A stored play could enter the rankings during publication, including a tie or improvement that left the pass count unchanged. If applying a new curve discovers more eligible plays, the worker rechecks the benchmarks. Regression cases cover 90%, 80% and a late 90% that lowers the 80% player's reward from 120 to 115. |
| 4× faster ingestion | **Partial.** Small history imports exceeded 4×. Fresh first-place histories on five million plays improved 1.78× for BeatLeader and 1.83× for ScoreSaber. The [live results](score-scale.md#live-comparison-at-20-ranked) and [rank experiment](score-concurrency.md) give costs for the measured designs. They do not prove that every possible design falls short. |
| 10,000 individual map edits | Clarified the timer. Each edit builds its own request and calls the API service. Queue backpressure and final drain count. HTTP, authentication and the algorithm's external data gathering are outside the measurement. |

### Operational limits

- Keep `Scores__DeferHistoryRanks` off when readers require an immediately current position. With it enabled, history writes persist a pending map in the scoring transaction. The worker deletes that record and updates ranks atomically. Live ranks remain inline.
- The general curve queue is still in memory. Replaying a play with a new top accuracy can repair a missed update. If an update was lost and the new leader tied an existing accuracy, a duplicate play alone cannot establish how many players contributed that accuracy. [Explicit score recalculation](../../../tests/GuildSaber.Common.UnitTests/Features/PointCurves/PointCurveIngestionRegressionTests.cs) rechecks the benchmarks and repairs the tie.
- A future worker must retain transaction retries. During the five-million-play cross-check, overlapping writes raised PostgreSQL `40001` with retries disabled. The API's registered Npgsql execution strategy retried the same conflict successfully. The member concurrency test now uses the API's database and member registrations.
- The rank queue is the only durable background handoff added here. Score pulling still runs with the API, so deployments can interrupt imports. A separate puller and broker remain future work.

### Verification

Checks used .NET 11 Release and two disposable PostgreSQL 19.0 containers with memory-backed data directories and 384 MiB of shared buffers each. Local fixtures supplied the provider responses. The [test instructions](../../../tests/GuildSaber.Common.UnitTests/README.md) describe the feature suite and database isolation. Tests that contact external services were excluded.

| Check | Evidence |
| --- | --- |
| API, C# client and tests | Release build succeeded with zero compiler errors and warnings. **533 feature checks** and **36 strong-type checks** passed. The normal feature run skipped 11 opt-in cases. |
| Opt-in workloads | All 11 small benchmark cases passed with the benchmark switch enabled. The concurrent and community fixtures have separate switches and are reported below. |
| Public contract | The API and website OpenAPI files matched. Changes were confined to three descriptions. Regenerated the website client, type-checked the application and ran all **69 website tests** successfully. |
| Database | EF reported no pending model changes. Applied all three migrations after Initial, rolled back to Initial and reapplied them. Checked the player/difficulty index, pending-rank table and ranked-score fillfactor after each step. |
| Static analysis | JetBrains 2026.3.2 Inspect Code reported zero errors, 113 warnings and 92 suggestions across the files inspected. Of the warnings, 39 refer to changed lines. See the breakdown below. |
| Concurrent imports | The final build imported 100 histories of 1,000 plays with eight simultaneous imports and 200 shared ranked maps. Each mode started with an empty score history. Final rank checks passed for inline updates, the background worker and a single refresh at the end. |

#### Remaining IDE warnings on changed lines

| Count | Reason for retaining the code |
| ---: | --- |
| 10 | Private static fields match the existing `_camelCase` query, cache and SQL fields in the API. |
| 11 | Test callbacks capture disposable fixtures or synchronization objects. The tests await the callbacks or join all tasks before leaving the scope. |
| 8 | Assertions check exact rewards that are representable at the expected precision. Fractional weighted totals have separate tolerance checks. |
| 4 | Test HTTP clients use an object initializer for a constant local provider URI. |
| 3 | The comparer handles null entries and unloaded score navigation properties, preserving the previous ordering for partially loaded entities. |
| 2 | A scale assertion counts and then iterates a group in an in-memory lookup. This does not execute another database query. |
| 1 | Integer division deliberately assigns maps to discrete difficulty pools in the benchmark. |

#### What ran at each scale

| Fixture | Coverage during this review |
| --- | --- |
| 5,000 members, 5,000,000 plays, 10,000 ranked maps | Started with the pre-review assembly. Rebuild, reweighting, curve overrides, achievement edits, ranked-map criteria changes, both providers, live plays, global bonus and all 10,000 derived curves passed. Stored play counts ranged from 200 to 1,800, with median 1,000 and 20% ranked. |
| Same fixture after two more imports | With the revised API and its production database setup, recomputed unweighted points, XP and progress during the individual curve edits. Verified all 5,002 player totals by independently folding 1,000,404 selected rewards. Compared every member's XP and all 123,151 achievement records for pass counts and earned status before and after the refresh. |
| Individual edits on that large fixture | **Partial rerun.** The pre-review process was stopped within the review window. Independently checked the first 3,000 maps using SQL against the stored plays. All 303,371 selected scores matched the expected reward and dense rank. The earlier [completed 10,000-edit timing](score-scale.md#an-algorithm-writes-10000-individual-curves) remains a separate measurement. |
| 100 members, 100,000 plays, same 10,000 ranked maps | The reduced fixture ran twice, including once with the final API build. Each run submitted 10,000 individual service calls through the production worker. Each waited for the queue to drain, checked every saved curve, 20,404 selected scores and 102 weighted totals, then verified a 100-play live stream with 20 ranked plays. |

The large cross-check and reduced run used temporary variants of the [community fixture](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.Scale.cs). The committed fixture retains the full 5,000-member workload. Both reduced runs kept the same distribution, both history imports, the [individual edit producer and worker](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ScaleCurveBurst.cs), and the final live stream. They skipped the separate rule-edit and global-settings phases. The edit stage took 4 min 57 s in the first run and 3 min 42 s in the final run. Other work on the host differed between runs. Neither timing predicts the wait for 5,000 players.

### Repeating the checks

From the repository root, run these checks with Docker available. If `GUILDSABER_TEST_POSTGRES` is set, the [test harness](../../../tests/GuildSaber.Common.UnitTests/README.md) uses that server first. Only use an isolated test server that allows creating and dropping databases.

```sh
export GUILDSABER_TEST_CONTAINERS=true
dotnet build -c Release -p:OpenApiGenerateDocuments=false tests/GuildSaber.Common.UnitTests
test_assembly=tests/GuildSaber.Common.UnitTests/bin/Release/net11.0/GuildSaber.Common.UnitTests.dll
dotnet "$test_assembly" --treenode-filter '/*/GuildSaber.Common.UnitTests.Features.*/*/*' --maximum-parallel-tests 5
dotnet "$test_assembly" --treenode-filter '/*/*StrongTypes/*/*'
GUILDSABER_BENCHMARK=1 dotnet "$test_assembly" --treenode-filter '/*/*/*/Benchmark*' --maximum-parallel-tests 1
```

For the [concurrent test](score-concurrency.md#reproduce) use `GUILDSABER_CONCURRENT_EXISTING=0`, one group, eight workers and no fillfactor override to reproduce this review. The [full-scale instructions](score-scale.md#reproduce) run every stage including the 10,000 individual edits.

**Standards** had 10 findings, led by incorrect achievement eligibility in the ADR. **Spec** had 9 findings, led by the rolled-back write escaping the ownership lock.
