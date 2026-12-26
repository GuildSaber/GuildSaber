# Wait times with five million plays

**Applying 10,000 individual map curves took 30 min 01 s** with a single producer and the API’s normal heavy worker. Changing one setting across all maps took 11 min 23 s for the bonus or 15 min 57 s for score-derived curves. For comparisons against the original backend on smaller datasets, see [imports](score-ingestion.md) and [rule edits](score-edits.md).

**The 4× goal depended on the operation.** In four fresh processes per build the medians improved from 17.86 s to 10.04 s for BeatLeader and from 6.54 s to 3.58 s for ScoreSaber. All ranked plays took first place, shifting the existing leaderboard. Repeat imports improved by 10.21× and 14.60×. In a separate [warm process comparison](#first-imports-with-a-running-process), new histories improved by 6.17× and 2.13×. [Full results and run order](#a-direct-comparison-after-review) include the slower observations.

**Save** ends when the service returns. **Total** starts at the same time and includes finishing all jobs scheduled by that operation. For a single edit the queue starts empty. Existing queue delays, HTTP, authentication, retries and competing traffic can add time. An accepted edit can be visible while the leaderboard still reflects the old rules.

## One edit

| Change | Save | Total | Save on undo | Total on undo |
| --- | ---: | ---: | ---: | ---: |
| Change point weighting from 0.95 to 0.90 | 768 ms | 27.01 s | 2 ms | 8.56 s |
| Override a curve on a map played by 100 members | 74 ms | 0.67 s | 58 ms | 0.28 s |
| Override a curve on a map played by 5,000 members | 29 ms | 18.52 s | 11 ms | 6.11 s |
| Rename an achievement | 545 ms | 0.55 s | 103 ms | 0.10 s |
| Change XP per pass from 2.5 to 2 | 68 ms | 14.87 s | 44 ms | 8.90 s |
| Raise required passes from 8 to 16 | 55 ms | 8.49 s | 24 ms | 12.65 s |
| Require 90% accuracy on the 100-member map | 716 ms | 16.11 s | 56 ms | 16.17 s |
| Require 90% accuracy on the 5,000-member map | 29 ms | 23.32 s | 52 ms | 26.64 s |

Weighting has no write endpoint. Its timer covers saving the multiplier and calling the points pipeline for both point systems. Undoing a curve override deletes it. A rename schedules no work. The XP and pass changes affect one 625-map achievement and can also affect dependent XP thresholds.

The map timer starts at proposal acceptance, with submission and voting outside the measurement. Every play on the edited map falls below 90%. The worker invalidates 200 or 10,000 ranked scores across both point systems. Removing the rule restores selection and dense ranks. Both revisions refresh member stats for the entire context, which explains why a map with just 100 players still takes seconds.

## All 10,000 maps

| Change | Save | Total | EF commands |
| --- | ---: | ---: | ---: |
| Change the global accuracy bonus | 2.15 s | 11 min 23 s | 121,458 |
| Generate score-derived curves | 3.01 s | 15 min 57 s | 241,771 |

Two settings changes use the unweighted point system. First the accuracy bonus changes from 25% to 50%. Then the policy changes from editable to score-derived with runner-up reward fractions of 80% and 60%. Each setting change schedules one job. It revisits eligible maps in order, then refreshes member totals for that point system and checks achievements in the affected context. Generation also has to find the best eligible scores, publish each curve and score the map again. Verification checks the expected number of overrides and member totals.

### An algorithm writes 10,000 individual curves

| Milestone | Time since the first edit |
| --- | ---: |
| 10 calls returned | 0.35 s |
| 100 calls returned | 1 min 06 s |
| 1,000 calls returned | 2 min 53 s |
| 5,000 calls returned | 14 min 00 s |
| 9,000 calls returned | 26 min 06 s |
| 10,000 calls returned | 29 min 58.69 s |
| Last recalculation finished | 30 min 00.89 s |

The median service call took **119.9 ms**, the 95th percentile took **249.3 ms** and the slowest took **30.06 s**. Only 2.20 s of work remained after the last call returned. A caller that waits for every write can spend most of the run waiting for the worker. For a scheduled algorithm, allow for the full run and avoid overlapping sweeps.

The [burst test](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ScaleCurveBurst.cs) uses the other point system, which remains editable and weighted at 0.95. One in-process caller submits a different three-sample curve per map, starting with the shared map. Each call goes through `PointCurveService.PutAsync` in a fresh scope with no delay between calls. At 90% accuracy the bonus fraction ranges from 0.45001 to 0.55. All prior scores are at or below 90%, so every curve changes the points awarded.

The test uses the API's actual heavy worker and a queue capacity of ten. A full queue delays the caller. A final queue marker records when every earlier job has run. The timer includes computing the test reward, constructing each request, calling the service and waiting for queue space. It excludes a real algorithm’s data collection, HTTP and authentication. The test checks all 10,000 saved curves, 1,000,404 selected scores and 5,002 weighted totals after the marker.

PostgreSQL spent 792.19 s across 10,039 batches of member point updates. The bonus and generation jobs each used 40 batches. A future bulk operation could keep one curve per map, rerank each changed map and refresh affected members once. This would require recovery after partial failures and a decision about when intermediate totals become visible. The test only measures the current API path.

## Imports and live plays

For 100 simultaneous imports, see [when to defer map ranks](score-concurrency.md).

These single measurements come from the original sequence of edits. See the [subsequent comparison](#a-direct-comparison-after-review) for four runs on each build.

| Operation | Backend time |
| --- | ---: |
| Import 1,000 BeatLeader plays for a new member | 5.90 s |
| Repeat the same BeatLeader import | 1.23 s |
| Import 1,000 ScoreSaber plays for a new member | 2.86 s |
| Repeat the same ScoreSaber import | 0.30 s |
| Recalculate one stored history of 1,000 plays | 0.64 s |
| Four live ranked BeatLeader plays in sequence | 135 ms total, 34 ms each on average |
| Sixteen live unranked BeatLeader plays in sequence | 66 ms total, 4 ms each on average |

The history tests include parsing ten pages of 100 plays, score statistics with 128-sample graphs, persistence, ranking, points, achievements and XP. Both provider clients receive local HTTP responses and all maps are already known. Real provider latency and rate limits are excluded. BeatLeader ran first. These times depend on service warm-up and should not be used to predict a network import of all 5,000 histories. The live sample uses editable curves and does not trigger automatic curve generation.

### A direct comparison after review

The times above describe one run before review. For a second comparison, we restored editable curves and the 25% bonus, regenerated the two million ranked rows from the five million original plays, then rebuilt member stats. The two test players kept their linked accounts but started each comparison with no plays. The [history fixture](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ScaleHistory.cs) workloads went through the end of queued processing on both builds. Both used the composite score index. The baseline C# sources for the API, common library and database matched `5a392321`. The updated API included the fix for stale member snapshots.

| 1,000 plays, four-run median | Original | Updated | Speedup | EF commands, before → after |
| --- | ---: | ---: | ---: | ---: |
| BeatLeader import | 17.864 s | 10.041 s | 1.78× | 5624 → 108 |
| BeatLeader repeat | 13.096 s | 1.282 s | 10.21× | 5619 → 96 |
| ScoreSaber import | 6.544 s | 3.580 s | 1.83× | 5632 → 116 |
| ScoreSaber repeat | 4.039 s | 0.277 s | 14.60× | 4629 → 98 |
| Recalculate stored plays | 4.695 s | 0.661 s | 7.10× | 2620 → 36 |

Every ranked play takes first place. That gives each new member 200 passes and 400 first-place rows across the two point systems. Both builds changed the dense ranks of 79,614 existing rows across the two players. Each verification checked 1,000 plays with statistics, selected scores, points, 32 earned achievements, four category balances and 580 XP. Both providers returned synthetic HTTP responses with no network delay.

The first new BeatLeader import immediately after regenerating the rankings took **61.61 s**. PostgreSQL recorded 36.19 s across its first three rank updates alone, with 13,345 shared blocks read. That one run illustrates how much the starting state can matter. It remains in the table. The timing differences include storage and cache effects. Repeat imports leave the existing players’ ranks unchanged.

For 4× at the fresh-process medians, BeatLeader would need to finish within 4.466 s and ScoreSaber within 1.636 s. Even the fastest observed updated runs (5.643 s and 2.166 s) missed those budgets. The observations do not set a lower bound for a different implementation.

<details>
<summary>All four measurements per build, in seconds</summary>

| Operation | Original | Updated |
| --- | --- | --- |
| BeatLeader import | 12.392, 57.795, 12.273, 23.337 | 61.608, 7.310, 12.772, 5.643 |
| BeatLeader repeat | 5.475, 20.717, 5.297, 51.918 | 0.649, 1.000, 1.564, 1.966 |
| ScoreSaber import | 6.513, 6.574, 6.062, 50.603 | 2.692, 4.469, 21.436, 2.166 |
| ScoreSaber repeat | 4.108, 3.868, 3.969, 5.142 | 0.261, 0.242, 0.389, 0.292 |
| Recalculate stored plays | 5.150, 4.241, 5.208, 1.888 | 0.607, 0.662, 0.710, 0.660 |

Each process did a BeatLeader import and repeat, a ScoreSaber import and repeat, then a stored BeatLeader recalculation. Processes ran in the order updated, original, original, updated, twice. Between processes we cleared the two test players’ plays, progress and balances and restored the affected ranks. The combined scale test below runs the operations once on the current checkout. It includes a further 20 live plays at the end of the history phase.

</details>

### First imports with a running process

A separate test used one process per build. It excluded one warm-up pair and then measured three pairs of new imports. Each pair started with the same two linked players and empty histories. The test restored the original ranks and member state between pairs. It used the same data and assertions as above and created a new service provider for each pair. The baseline ran first. Database caches and disk activity varied. These are three observations under one run order.

| 1,000 plays | Original median | Updated median | Speedup | Updated rank SQL median |
| --- | ---: | ---: | ---: | ---: |
| BeatLeader | 16.248 s | 2.634 s | 6.17× | 0.258 s |
| ScoreSaber | 5.517 s | 2.587 s | 2.13× | 0.261 s |

| Timed observations in seconds | Original | Updated | Rank SQL within updated time |
| --- | --- | --- | --- |
| BeatLeader | 16.248, 5.364, 19.802 | 2.148, 3.706, 2.634 | 0.258, 0.260, 0.230 |
| ScoreSaber | 5.446, 5.517, 30.578 | 7.033, 2.587, 2.335 | 0.282, 0.261, 0.246 |

**What would have to change to reach 4×?** The ScoreSaber median would need to fall to 1.379 s. Subtracting the full execution time of the dense rank updates from each trial still leaves a median of 2.326 s. Even a free rank statement would give at most **2.37×** if everything else stayed fixed. The rank time comes from differences in `pg_stat_statements.total_exec_time` for the rank updates before and after each import. It excludes other commands and transaction commits. Avoiding writes could change those costs too. This bound applies only to removing the statement’s measured time. It cannot prove a 4× speedup impossible for every design.

### What if ranks were computed on read?

An exploratory SQL query calculated dense ranks for all 2,000,800 selected rows after the two new imports and matched every stored rank. A separate query returned the same top 25 entries using either the saved rank or `DENSE_RANK() OVER (ORDER BY "RawPoints" DESC, "EffectiveScore" DESC)` for a single map and point. Both queries filtered selected valid or accepted scores and sorted by raw points, effective score and ID, descending.

| One top-25 read | Stored rank | Calculated rank |
| --- | ---: | ---: |
| Map with 100 players | 0.040 ms | 0.056 ms |
| Map with 5,000 players | 2.064 ms | 2.288 ms |

These are PostgreSQL execution medians over 20 reads per variant with alternating order after discarding two warm-ups. `EXPLAIN (ANALYZE, TIMING OFF)` excludes HTTP, ORM and network time. The observed read cost looks small enough to investigate. This experiment did not measure ingestion with rank writes removed. A change to this model would have to preserve rank across [search and pagination](../../../src/GuildSaber.Api/Features/Leaderboards/Http/Endpoints.cs), effective-score sorting and every [ranked score response](../../../src/GuildSaber.Api/Features/RankedScores/Http/Mappers.cs). In particular, ranking a page after filtering by a player name would change the result. The branch continues to store ranks.

## Live comparison at 20% ranked

The [mixed live test](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.ScaleLive.cs) sends 100 consecutive BeatLeader plays for the member who already has 1,020 plays. Twenty are fresh passes on ranked maps. None displace a benchmark. Both workers add 100 plays, 20 passes per point system and 50 XP, finishing at 640 XP and 32 earned achievements. Commands dropped from 1,481 to 661.

These checks used the five-million-play database after the curve burst. The baseline uses the serial worker steps from `5a392321`, including both member pipelines. Both versions use the same schema with the new composite score index. Each invocation ran in a fresh test process. Before each invocation we removed only the test plays and restored that member’s original stats and the affected ranks. The full time includes first use of the scoring code. The last 90 exclude the first ten arrivals and still contain 20% ranked plays.

| Four runs per build, median | 100 plays before | 100 plays after | Speedup | Last 90 before | Last 90 after | Speedup |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Initial comparison | 6.570 s | 2.673 s | 2.46× | 4.577 s | 1.146 s | 3.995× |
| Narrower duplicate queries | 13.502 s | 6.034 s | 2.24× | 9.010 s | 3.817 s | 2.36× |
| Narrower queries with WAL timing | 6.529 s | 2.574 s | 2.54× | 4.553 s | 1.072 s | 4.25× |
| After review fixes | 10.953 s | 5.490 s | 1.99× | 8.705 s | 3.550 s | 2.45× |

The second and third rounds used identical scoring code. The fourth ran after the member snapshot fix and a member rebuild, also with WAL timing enabled. Both builds slowed down in rounds two and four. The differences between rounds do not isolate the effect of the query change. The third round recorded 320 client backend WAL synchronizations and 336 ms of sync time at the median before, compared with 140 and 138 ms after. Synchronization alone cannot explain the full remaining time.

**The 4× goal was missed for complete live streams in all four rounds.** In the last comparison, 4× on all 100 plays would require 2.738 s or less. The 20 ranked plays alone took a median 3.244 s. Making just the unranked path free could therefore reach at most 3.38× on these runs. The same calculation gives 3.18× in round three (6.529 s baseline and 2.055 s ranked). This bound leaves open faster ranked writes, lower first-use costs or a different design.

<details>
<summary>Full 100 / final 90 times in milliseconds for the matched trials</summary>

| Round | Before | After |
| --- | --- | --- |
| Initial | 6572 / 4595, 6569 / 4562, 6485 / 4488, 6604 / 4593 | 2622 / 1110, 2663 / 1130, 2683 / 1162, 4290 / 1747 |
| Narrower queries | 12176 / 9316, 15301 / 8704, 14828 / 12353, 12038 / 6175 | 6947 / 3298, 5301 / 3543, 5880 / 4091, 6188 / 4339 |
| WAL timing | 6349 / 4446, 6527 / 4561, 6532 / 4558, 6539 / 4549 | 2627 / 1074, 2533 / 1046, 2576 / 1107, 2572 / 1070 |
| After review fixes | 8218 / 5523, 8403 / 6255, 15488 / 12665, 13502 / 11154 | 3975 / 2278, 5305 / 3801, 5676 / 3924, 6371 / 3300 |

In the first and third rounds the build order was before, after, after, before, after, before, before, after. The second and fourth rounds used the reverse order. The combined test below runs the current worker once in the same process as the other phases, so it will already have warmed up.

</details>

## Rebuilding member stats

Starting with ranked scores but empty member stats, it took **19.92 s** to rebuild points, progress and XP for all 5,000 members. The first run before increasing the achievement query page size took 61.29 s. Cache and storage conditions varied across runs.

The pipeline reads pass groups for up to 16,384 maps at once while still matching pools and categories in groups of 512. The 128-member limit bounds the player ID payload to 8 MiB per pass page before array and object overhead. PostgreSQL recorded 40 pass lookup queries taking 1.89 s in total, down from 783 taking 21.91 s. The full rebuild used 1,023 EF commands, down from 1,766.

### Verification after review

A new regression test showed that a waiting batch could erase a restored pass when another refresh saw unchanged totals. Each refresh now advances the member row version so the waiting batch retries. The tests cover points alone, achievements alone and both together.

After the fix, a rebuild from empty member stats on the post-burst database took **16.89 s**. All 5,002 member rows, 50,020 point balances, 20,008 category XP balances and 123,151 achievement records matched the saved state in both directions. The comparison excluded generated point-stat IDs. Independent checks of the 10,000 saved overrides, selected scores and both leaderboards also passed. This was a correctness check with two additional players and different curves, so its time is separate from the 5,000-member comparison.

## Workload and limits

- One context with 5,000 members, 10,000 ranked maps and 10,000 unranked difficulties. Five equal groups have 200, 600, 1,000, 1,400 and 1,800 stored plays. This makes both the median and mean 1,000. A heavier tail would raise the total.
- Exactly 20% match ranked maps. Each match is a different map for that player, so one million plays qualify for both point systems and yield two million ranked rows. All members share one map. Most other maps have about 100 players. Repeats, invalid plays and different popularity distributions would change the costs.
- The initial BeatLeader histories omit optional statistics graphs. The context uses one unweighted and one weighted point system, four categories, 16 pass achievements and 16 XP checkpoints with prerequisites. Accuracy ranges from 65% to 89% before the two new imports.
- The large point-wide jobs run after both imports and 20 live plays. At that point the database contains 5,002 members, 5,002,020 plays and 1,000,404 selected scores per point system.
- .NET 11 Release, Ryzen 5 7530U, PostgreSQL 19.0 in Docker on local disk with 512 MiB shared buffers, connection pooling, fsync, synchronous commit and full-page writes enabled. The benchmark ran in stages on one database, with fresh test processes for different operations. One observation per direction includes first-call costs. Individual commits occasionally waited several seconds for PostgreSQL WAL synchronization. The burst percentiles describe calls within one run. These figures do not establish production latency bounds.
- Setup and assertions run outside the timers. The [initial points-only edits](score-review.md#measured-revisions) preceded the increase in achievement query page size. The updated rebuild through the 10,000-curve burst used the larger pages. The mixed live comparison also tested narrower duplicate queries and the member snapshot fix. The 10,000-edit burst was timed before the review fixes and its stored results were rechecked afterward. Checks cover persisted edits, member totals, ranks, XP and progress as applicable.

## Reproduce

Run the [opt-in scale test](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.Scale.cs) on an idle machine with several GB of free disk space. It creates a new database, seeds the plays and rankings directly, runs all phases in one process and deletes its database afterward. The seed duration is separate from application import times.

```sh
dotnet build -c Release -p:OpenApiGenerateDocuments=false tests/GuildSaber.Common.UnitTests
GUILDSABER_TEST_CONTAINERS=true GUILDSABER_SCALE_BENCHMARK=1 \
  dotnet tests/GuildSaber.Common.UnitTests/bin/Release/net11.0/GuildSaber.Common.UnitTests.dll \
  --output Detailed --no-ansi --maximum-parallel-tests 1 \
  --treenode-filter '/*/*/MemberStatsPipelineTests/BenchmarkCommunityScale'
```

For custom PostgreSQL settings, set `GUILDSABER_TEST_POSTGRES` to an isolated server as described in the [test guide](../../../tests/GuildSaber.Common.UnitTests/README.md). These measurements used a 300-second command timeout in the connection string.
