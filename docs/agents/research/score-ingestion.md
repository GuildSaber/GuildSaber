# Score ingestion on PostgreSQL

For absolute times with 5,000 members and 10,000 ranked maps, see [the five-million-play benchmark](score-scale.md). The [branch review](score-review.md) covers correctness fixes, verification and remaining limitations.

The 4× target was met for the small history imports below, including points and achievements, on both storage configurations. The slowest bulk import speedup here was 7.70×. In the later [five-million-play comparison](score-scale.md#a-direct-comparison-after-review), new histories that took first place on every ranked map improved by 1.78× to 1.83× in fresh processes. Serial live plays improved by 1.36× to 2.22×. Those measurements leave open whether a different design could reach 4× on individual plays.

For changes to existing scores, see [editing points, achievements and ranked maps](score-edits.md). The edit benchmarks include the subsequent change to how the curve pipeline finds affected members.

## Results

The baseline is `5a392321` on `feature/backend-update-refactor` with measurement fixtures added. The [updated build](score-review.md#measured-revisions) batched imports, ranking and member refreshes and could retry failed curve rerankings. The table shows wall-clock medians of three timed runs after one warm-up. The updated build ran first. Each benchmark had exclusive use of the test server.

Both builds used .NET 11 Release, PostgreSQL 19.0 in Docker on the same laptop (Ryzen 5 7530U), connection pooling and disk-backed storage. PostgreSQL had `fsync`, `synchronous_commit`, `full_page_writes`, `pg_stat_statements.track_planning` and WAL I/O timing enabled. EF command counts exclude transaction control and can include several SQL statements in one command.

| Workload | Baseline | Updated | Speedup | EF commands, before → after |
| --- | ---: | ---: | ---: | ---: |
| BeatLeader history, 100 plays | 3,859.3 ms | 170.4 ms | 22.65× | 1,217 → 24 |
| ScoreSaber history, 100 plays | 2,108.1 ms | 273.8 ms | 7.70× | 1,214 → 21 |
| Three histories and all curve updates, 192 plays | 14,908.9 ms | 1,485.0 ms | 10.04× | 9,259 → 472 |
| Repeat the same BeatLeader history | 3,796.8 ms | 101.0 ms | 37.59× | 1,210 → 17 |
| Rerank 100 stored plays | 2,152.8 ms | 37.5 ms | 57.41× | 913 → 16 |
| Rebuild the stats of 160 members | 4,890.4 ms | 300.1 ms | 16.30× | 1,603 → 14 |
| 100 serial live plays | 6,837.9 ms | 3,082.7 ms | 2.22× | 2,201 → 1,701 |
| 48 serial live plays with curve updates | 5,445.1 ms | 3,971.5 ms | 1.37× | — |

<details>
<summary>Three timed runs per build in milliseconds</summary>

| Workload | Baseline | Updated |
| --- | ---: | ---: |
| BeatLeader history, 100 plays | 3,859.3 / 3,582.8 / 4,564.0 | 215.1 / 170.4 / 166.6 |
| ScoreSaber history, 100 plays | 2,140.4 / 2,108.1 / 2,103.5 | 216.8 / 332.4 / 273.8 |
| Three histories and all curve updates, 192 plays | 19,341.5 / 14,908.9 / 14,584.8 | 1,485.0 / 1,478.4 / 1,732.3 |
| Repeat the same BeatLeader history | 3,796.8 / 3,147.0 / 5,199.0 | 122.6 / 101.0 / 88.3 |
| Rerank 100 stored plays | 2,152.8 / 1,823.3 / 3,148.9 | 48.9 / 37.5 / 32.4 |
| Rebuild the stats of 160 members | 11,161.1 / 4,890.4 / 4,500.8 | 300.1 / 301.7 / 277.9 |
| 100 serial live plays | 6,837.9 / 6,150.1 / 12,000.3 | 3,317.6 / 3,082.7 / 2,949.0 |
| 48 serial live plays with curve updates | 5,475.0 / 5,445.1 / 5,361.6 | 3,971.5 / 4,456.8 / 3,680.8 |

</details>

### Sensitivity to storage and run order

For a second comparison the baseline ran first and PostgreSQL used a temporary memory-backed data directory. This removes most of the disk synchronization cost while retaining the same scoring code, fixtures and assertions. Both builds used the same temporary server. These are separate measurements, and timing can also vary with load on the host.

| Workload | Baseline median | Updated median | Speedup |
| --- | ---: | ---: | ---: |
| BeatLeader history, 100 plays | 1,915.5 ms | 175.9 ms | 10.89× |
| ScoreSaber history, 100 plays | 1,850.2 ms | 161.9 ms | 11.43× |
| Three histories and all curve updates, 192 plays | 12,603.2 ms | 1,467.7 ms | 8.59× |
| Repeat the same BeatLeader history | 1,801.9 ms | 103.2 ms | 17.46× |
| Rerank 100 stored plays | 1,223.7 ms | 34.1 ms | 35.89× |
| Rebuild the stats of 160 members | 4,288.7 ms | 182.7 ms | 23.47× |
| 100 serial live plays | 4,016.7 ms | 2,945.9 ms | 1.36× |
| 48 serial live plays with curve updates | 4,671.2 ms | 2,201.2 ms | 2.12× |

The HTTP handlers serve synthetic provider payloads immediately. The history timings include parsing, mapping, ownership checks, duplicate detection, raw and ranked writes, selection, ranks, weighted totals, achievements and XP. Database creation, seeding, resets and verification run outside the timers. The live tests start with a mapped play and wait for each score to finish before sending the next one.

The ratios describe these workloads. They do not predict production network latency, request throttling, lock contention or queue depth. If a provider takes the same time `W` on the critical path of both runs, a baseline local time `B` and optimized time `N` give a speedup of `(W + B) / (W + N)`. Even eliminating all local work cannot reach 4× when `W > B / 3`. Overlapping independent HTTP requests can reduce that wait.

## What the tests cover

- [BeatLeader](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.IngestionBenchmark.cs) imports 100 plays on 100 maps, repeats the same import and then reranks stored plays. A second player submits 100 better scores serially. The fixture checks selected ranks for both weighted point systems, pass counts, point values, 1,000 XP and 51 earned achievements.
- [ScoreSaber](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ScoreSaberBenchmark.cs) imports 100 fresh clears with 100 statistics responses and checks the same rankings and member totals.
- [Score-derived curves](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.CurveBenchmark.cs) imports three 64-play histories at 70%, 80% and 90% accuracy. Each new player takes first place on every map. The timer includes draining the curve queue after each history. Assertions cover the top three benchmarks and the updated ranks, points and XP for all three players.
- [Live curve changes](../../../tests/GuildSaber.Common.UnitTests/Features/PointCurves/PointCurveIngestionRegressionTests.Benchmark.cs) process 48 plays across two maps and 24 players. This test drains the queue after **every play** and checks both leaderboards and progression.
- [Member refresh](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.MemberBenchmark.cs) starts from 10,880 stored plays and 21,760 ranked scores for 160 players across 128 maps. It clears derived rows before each run. Both weighted and unweighted points, four categories, 16 pass achievements and 16 XP checkpoints with prerequisites are rebuilt.

## Implementation and trade-offs

Histories share the ownership check and raw score write across up to 128 distinct plays for one account. A repeated identity or account change ends the batch. ScoreSaber overlaps up to ten statistics downloads per import and consumes responses in provider order. If a page download or mapping fails, the importer finishes the previously mapped plays before propagating the error. Cancellation skips that final batch. Duplicate checks for both providers now fetch seven fields per matching score and omit the statistics graphs.

Ranking rereads candidates after taking the [player and map locks](../../adr/0003-lock-ranked-score-writes-by-map.md). It projects scoring inputs without the full statistics graphs, reevaluates all versions, skips unchanged rows and updates dense ranks for a set of maps. Score-derived curve updates group up to 16 maps per point. If publication fails, the worker tries each map separately in a fresh scope and reports any remaining failures. If reranking fails after publication, it retries only the changed maps and uses the published curves.

Point totals and achievements share one repeatable-read transaction for up to 128 members. Points use the selected valid or accepted scores. Achievement passes include unselected valid or accepted scores and count each map once. The evaluator matches map pools in pages of 512 maps and shares matches across members. Each refresh advances the parent member's row version even when totals stay unchanged. This costs a write per refreshed member and makes a waiting batch with an older snapshot retry. A combined refresh advances the version once.

The index migration replaces `Scores(PlayerId)` with `Scores(PlayerId, SongDifficultyId)`. The first column still supports player lookups. The second supports the history cursor and narrows duplicate and ranking reads. Existing scores need no reimport.

Serial live writes have less work to share. In the 100-play serial test, the command count fell from 2,201 to 1,701. If every command cost the same, this reduction alone would give a 1.29× speedup. Raw persistence, ranking and member projections have separate commit boundaries. A ranking failure must leave the raw play available, ranking reads must see changes committed while waiting for locks, and progression needs a consistent snapshot. An experiment disabling EF savepoints yielded about 5% at the median across 30 alternating pairs of ten-play groups. The normal savepoint behavior remains enabled.

## Reproduce

From the repository root with .NET 11 and Docker available, compare the current checkout with the unchanged backend plus the small benchmark fixtures. The current checkout includes fixes made after the [reported runs](score-review.md#measured-revisions).

```bash
baseline=$(mktemp -d)
git archive b2dc1a5c | tar -xf - -C "$baseline"

measure_ingestion() (
    cd "$1" || exit 1
    project=tests/GuildSaber.Common.UnitTests
    dotnet build -c Release -p:OpenApiGenerateDocuments=false "$project" || exit 1
    GUILDSABER_TEST_CONTAINERS=true GUILDSABER_BENCHMARK=1 \
        dotnet "$project/bin/Release/net11.0/GuildSaber.Common.UnitTests.dll" \
        --output Detailed --no-ansi --maximum-parallel-tests 1 \
        --treenode-filter '/*/*/*/Benchmark*'
)

# Disk-backed runs used this order. Reverse it for the memory-backed comparison.
measure_ingestion "$PWD"
measure_ingestion "$baseline"
```

For a shared isolated PostgreSQL server, set `GUILDSABER_TEST_POSTGRES` as described in the [test guide](../../../tests/GuildSaber.Common.UnitTests/README.md). Each fixture creates and drops its own database. Use the same server and build settings for both versions. Compare iterations 1–3, excluding iteration 0. The live curve fixture prints its own median. This filter also selects the separate edit benchmarks on both builds.
