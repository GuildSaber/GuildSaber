# What happens when 100 players import at once?

**Keep ranks stored and update them inline by default.** On five million stored plays, a PostgreSQL storage change made immediate ranks about as fast as a background worker on shared maps, and faster when imports spanned the catalog. For bulk workloads, start by limiting the number of active histories. Eight beat 100 here. The optimum depends on the machine and provider delays. The limits here belong to the benchmark driver.

| 100 new histories with eight active at once | Original inline layout | Inline with extra page space | Worker with extra page space |
| --- | ---: | ---: | ---: |
| Everyone shares 200 ranked maps | 72.63 s | **44.70 s** | 44.58 s |
| Players cover 10,000 ranked maps | 54.89 s | **43.44 s** | 49.66 s |

These times include making **all ranks current**. The baseline uses the optimized ingestion pipeline on this branch with PostgreSQL's normal page layout. The inline speedups were **1.62×** and **1.26×**, respectively. Neither change reached 4× end to end. Rank SQL alone improved by **6.44×** on the 10,000-map workload. The [storage comparison](#can-we-keep-immediate-ranks-and-still-reduce-writes) explains the 223 MiB trade-off. [Average rank queries](#average-rank-across-maps) show what is lost if positions are computed on demand.

## How long did players wait?

All 100 requests start together. With eight slots, waiting for a slot counts towards the player's time. **Imports** ends when the last player's import returns, including points, achievements and XP. **Current** includes waiting until the rank worker has committed the last update. A player's rank can be stale during the import as well as after it returns.

The first experiment used the branch's original table layout before the storage change. **Inline** recomputes positions inside each scoring transaction. **Worker** records changed maps and refreshes them periodically. **End of backfill** waits for every history before starting the same refresh operation. That last policy is a diagnostic experiment. The API offers inline and periodic refresh.

### All 100 players share 200 ranked maps

| Active limit | Rank policy | Median player | 95th player | Imports | Current | Rank SQL calls | Rank rows rewritten |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 8 | Inline | 45.88 s | 68.71 s | 70.57 s | 70.57 s | 800 | 1,661,654 |
| 8 | Worker | 32.04 s | 49.46 s | 50.20 s | **53.16 s** | 40 | 537,318 |
| 8 | End of backfill | 28.27 s | 39.36 s | 40.58 s | **43.85 s** | 4 | 89,554 |
| 100 | Inline | 76.89 s | 101.69 s | 104.24 s | 104.24 s | 800 | 1,763,990 |
| 100 | Worker | 90.61 s | 90.91 s | 91.15 s | 95.91 s | 18 | 327,514 |

With eight active imports the worker avoided **68% of rank writes** and cut wall time by **25%**. Each rank update can change many existing players. PostgreSQL spent a combined 126.71 s executing inline rank updates and 28.93 s on worker rank updates. The importers' shared map lock statements took a combined 127.55 s, including time waiting for the worker's exclusive locks. These database timings include execution and waits. They overlap across sessions and cannot be added to wall time.

At 100 active imports the worker wrote fewer ranks but finished later than with eight active imports. PostgreSQL recorded 675.34 s summed over the 800 shared map lock calls. During the run many connections sat inside transactions waiting on the application. Parsing statistics, saving plays, selecting scores and refreshing member stats remain in every mode. Even a single final refresh still took 40.58 s to reach the end of imports, well over the 17.64 s budget for 4× at eight slots. Other implementations could have different limits.

### Two new players per map across 10,000 ranked maps

| Active limit | Rank policy | Median player | 95th player | Imports | Current | Rank SQL calls | Rank rows rewritten |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 8 | Inline | 33.90 s | 50.78 s | 52.67 s | **52.67 s** | 800 | 2,016,866 |
| 8 | Worker | 29.69 s | 42.00 s | **43.01 s** | 116.80 s | 187 | 1,356,146 |

With few overlapping maps, the eight importers can update ranks in parallel. The single worker can combine fewer updates and has to visit the entire catalog. It saved 9.66 seconds on the import path and spent another **73.80 seconds** catching up, taking **2.22× as long** to produce current ranks. This is the strongest reason to leave deferral off for a general deployment.

## Can we keep immediate ranks and still reduce writes?

**Leaving room on each PostgreSQL page almost erased the worker's advantage on shared maps.** With a fillfactor of 50 the same 200-map workload took 44.70 s inline and 44.58 s with the worker. A difference of 0.12 s is too small to call a winner from a single trial.

The `Rank` column has no index. If a changed row can stay on its original page, PostgreSQL can avoid adding entries to every index for the new version. PostgreSQL counts these as heap-only tuple updates, or HOT updates. At the usual fillfactor of 100 the initial load packs pages tightly. Setting it to 50 reserves about half the page for changes. The rank SQL and the ranking rules stay the same.

For this comparison each table was repacked with `VACUUM (FULL, ANALYZE)` before timing, including the control. This also rebuilt the indexes, so compare rows within this table. All cases used eight active histories. The log column measures write-ahead log bytes for the rank statements alone from `pg_stat_statements`. The HOT column uses `pg_stat_user_tables` counts for `RankedScores`.

| New plays cover | Fillfactor | Policy | Imports | Current | HOT updates | Rank log volume |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| 10,000 maps | 100 | Inline | 54.89 s | 54.89 s | 5.09% | 4,160 MiB |
| 10,000 maps | 75 | Inline | 47.34 s | 47.34 s | 54.56% | 2,625 MiB |
| 10,000 maps | 50 | Inline | 43.44 s | **43.44 s** | 99.13% | 650 MiB |
| 10,000 maps | 50 | Worker | 42.36 s | 49.66 s | 99.14% | 615 MiB |
| 200 maps | 100 | Inline | 72.63 s | 72.63 s | 25.38% | 2,078 MiB |
| 200 maps | 50 | Inline | 44.70 s | **44.70 s** | 91.95% | 415 MiB |
| 200 maps | 50 | Worker | 42.86 s | 44.58 s | 99.81% | 92 MiB |

Across all 10,000 maps, inline updated almost the same number of rows at fillfactor 100 and 50 (2,016,644 and 2,016,378). Rank statement execution fell from a combined 181.07 s to 28.11 s and rank log volume fell by 84%. Total time improved by 21%. Changes to indexed columns such as raw points or selection state do not receive the same benefit.

**Storage cost before imports** for two million ranked rows was 223 MiB for the table at fillfactor 100 and 446 MiB at 50. Including indexes, the totals were 537 and 760 MiB. The seeded database grew from 1,486 to 1,709 MiB. The effect on an older database depends on free space and the turnover of old row versions.

This performance branch sets the ranked score table's fillfactor to **50**. The migration changes the setting for future writes. It leaves the existing pages in place. The measured layout is most relevant to a fresh load. Test the trade-off on production-like storage before rollout. The benchmark repacks its private fixture to compare layouts. That step takes an exclusive table lock and is deliberately absent from the migration.

### Final verification on a fresh load

Using the checked-in migrations and the normal application setting, another run finished the 10,000-map workload in **35.61 s**. All 100 histories started together with eight slots. The median player finished in 21.35 s and the 95th in 34.38 s. The database reported fillfactor 50 without a benchmark override. Its 800 inline rank statements updated 2,016,422 rows and generated 691 MiB of log records. All final state checks passed.

This run used the [fixture after the fillfactor migration](score-review.md#measured-revisions), before the final review. It seeded the database in the same process, warming the code and data before the timer, and skipped the table rebuild. Its timing stands alone. To run the same workload on the current checkout, unset `GUILDSABER_CONCURRENT_FILLFACTOR`, use 50 groups and select inline ranks.

### Average rank across maps

The earlier [single-map top 25](score-scale.md#what-if-ranks-were-computed-on-read) was cheap to rank on demand. A whole-community average is a different query. We grouped selected valid or accepted scores for **every player and point** across maps. The result is one average per player and point, using only maps they passed. Ties use dense ranks. Both seeds had 2,000,000 qualifying rows and zero rank mismatches.

| Starting table | Average stored ranks | Calculate positions, then average |
| --- | ---: | ---: |
| Original | 452 ms | 1,866 ms |
| Fillfactor 50 | 491 ms | 1,891 ms |

These are PostgreSQL execution medians over five warm reads per variant with alternating order after one warm-up per variant. Both use a read-only transaction, JIT off, parallel query disabled, and `EXPLAIN (ANALYZE, BUFFERS, TIMING OFF)`. The original and repacked seed tables were read from local storage with warm caches. The wider table added 39 ms to the median stored-rank query. Computing ranks on demand was 3.85× slower than averaging stored ranks on that layout. The test excludes HTTP and result transmission. It measures a current snapshot. The application would still need to decide how to treat missing plays when defining an aggregate.

<details>
<summary>SQL for average position per player and point</summary>

```sql
SELECT "PlayerId", "PointId", avg("Rank")
FROM "RankedScores"
WHERE "IsSelected" AND "Type" IN (0, 3)
GROUP BY "PlayerId", "PointId";

SELECT "PlayerId", "PointId", avg(pos)
FROM (
    SELECT "PlayerId", "PointId",
           dense_rank() OVER (
               PARTITION BY "RankedMapId", "PointId"
               ORDER BY "RawPoints" DESC, "EffectiveScore" DESC
           )::int AS pos
    FROM "RankedScores"
    WHERE "IsSelected" AND "Type" IN (0, 3)
) ranked
GROUP BY "PlayerId", "PointId";
```

</details>

## What changes in the API?

Apply `QueuePendingMapRanks` and `ReserveMapRankUpdateSpace` before deploying. Leave `Scores__DeferHistoryRanks` unset for immediate ranks. Setting it to `true` changes the BeatLeader and ScoreSaber history paths. A live score still refreshes its maps immediately. Manual recalculations, map revisions and point curve jobs retain their existing handling. The [bulk debug operation](../../../src/GuildSaber.Api/Features/Debug/Http/Endpoints.cs) still walks players sequentially. The benchmark does not change how many histories the API schedules.

| Stage | What becomes visible |
| --- | --- |
| Save plays | Raw scores and their statistics |
| Score a batch | The player's selected scores and raw points, plus a durable record for each changed map when deferral is on |
| Finish history | Member point totals, passes, achievements and XP |
| Refresh ranks | Dense map positions for all point systems, including shifts to other players |

Ranked score responses can contain zero for new entries and older positions for existing entries. This can affect [ties when sorting by effective score](../../../src/GuildSaber.Api/Features/Leaderboards/Http/Endpoints.cs). A report such as average rank across maps can still read stored ranks. For a consistent post-backfill report, let imports finish and wait for pending ranks to clear, then use a consistent database snapshot. The table stores the current ranking only.

The [worker](../../../src/GuildSaber.Api/Features/Scores/Workers/PendingMapRankWorker.cs) checks for committed work at startup and waits two seconds between sweeps when enabled. It checks once per minute when disabled to catch late writes from an older instance during deployment. A slow sweep or repeated failure can extend the delay. Monitor the count and age of pending rows and worker error logs.

```sql
SELECT count(*) AS pending_maps, now() - min("QueuedAt") AS oldest
FROM "PendingMapRanks";
```

### Keeping a future worker separate

The [refresh pipeline](../../../src/GuildSaber.Api/Features/RankedScores/Pipelines/PendingMapRankPipeline.cs) needs a database context and cancellation token. The host owns polling and service lifetimes. The unit of work is a map ID. A consumer reads current selections and recomputes all point ranks, so duplicate requests can be combined. See [the transaction and lock order](../../adr/0003-lock-ranked-score-writes-by-map.md). A future worker can run the same operation outside the API while sharing PostgreSQL. If a broker is added, publish from committed work and acknowledge only after a successful refresh. Retain the durable record until processing succeeds.

These markers cover committed changes to ranked scores. They provide no record of a provider event missed during a deployment, or a play saved just before an interruption in scoring. Independent provider listeners would need their own durable capture, deduplication and recovery from upstream history. This experiment keeps the existing provider listeners and runs the rank worker inside the API.

## Reproduce

The [benchmark](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ConcurrentIngestion.cs) submits 100 new BeatLeader histories of 1,000 plays each to the application pipeline. Each history has 200 distinct ranked maps, with 800 unranked plays. Each ranked play qualifies for two point systems. Scores vary from 65% to 90%. The existing [five-million-play seed](score-scale.md#workload-and-limits) has 5,000 members, median 1,000 plays, 20% ranked, one map shared by everyone, and about 100 players on most other maps. The fixture starts with ranked scores and no prebuilt member totals. Across the cohort the new players cover 16 achievement pools, 16 XP checkpoints and four categories. In the 50-group layout each individual visits two categories. The point systems use editable curves.

Local HTTP responses include ten pages per player and a 128-sample graph for every play. Timing includes parsing, persistence and calculations. It excludes generating input, provider latency, rate limits, authentication, startup of the database and final assertions. After each run the fixture checks 5.1 million plays, statistics on every new play, all 2.04 million selected ranks against a fresh SQL window calculation, both point totals, pass counts, earned achievement counts, category XP sums, member XP and an empty pending table.

Each import trial used a fresh .NET 11 Release process on a Ryzen 5 7530U. Each comparison started from a copy of the same PostgreSQL 19.0 seed, with the indicated storage settings. All timed imports used tmpfs for PostgreSQL data and WAL. A separate local-disk setup was stopped during seeding due to sustained I/O stalls. These numbers exclude physical disk latency. The database had 512 MiB of shared buffers and 160 connections available, with a client pool limit of 128. Thread scheduling, commit order and cache state can change both time and the number of intermediate ranks written. Use these observations as examples for the stated workloads.

Run on an isolated PostgreSQL server as in the [test guide](../../../tests/GuildSaber.Common.UnitTests/README.md). The checked-in test seeds a fresh database and drops it on completion. Seeding takes several minutes outside the timers. Use a command timeout long enough for the seed and lock waits. These runs allowed 240 seconds. The commands below assume `GUILDSABER_TEST_POSTGRES` is set.

```sh
dotnet build -c Release -p:OpenApiGenerateDocuments=false tests/GuildSaber.Common.UnitTests
export GUILDSABER_CONCURRENT_BENCHMARK=1 GUILDSABER_CONCURRENT_EXISTING=1
export GUILDSABER_CONCURRENT_WORKERS=8 GUILDSABER_CONCURRENT_GROUPS=1
export GUILDSABER_CONCURRENT_FILLFACTOR=50
for mode in inline deferred batch
do
  GUILDSABER_CONCURRENT_RANKS="$mode" \
    dotnet tests/GuildSaber.Common.UnitTests/bin/Release/net11.0/GuildSaber.Common.UnitTests.dll \
    --output Detailed --no-ansi --maximum-parallel-tests 1 \
    --treenode-filter '/*/*/MemberStatsPipelineTests/BenchmarkConcurrentHistoryIngestion'
done
```

Set `GUILDSABER_CONCURRENT_FILLFACTOR` to 50, 75 or 100 to compare repacked tables. Without this setting the fixture uses the branch's normal storage policy without repacking. The [first experiment](score-review.md#measured-revisions) used fillfactor 100 without repacking, before the storage change. Setting the override to 100 on the current checkout runs the repacked control instead.

Set `GUILDSABER_CONCURRENT_GROUPS=50` for two players per map, or `GUILDSABER_CONCURRENT_WORKERS=100` for the unbounded run. The defaults for `GUILDSABER_CONCURRENT_PLAYERS` and `GUILDSABER_CONCURRENT_PLAYS` are 100 and 1,000. With `GUILDSABER_CONCURRENT_EXISTING=0` the test starts with empty leaderboards.
