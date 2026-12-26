# Editing points, achievements and ranked maps on PostgreSQL

For absolute times with 5,000 members and 10,000 ranked maps, see [the five-million-play benchmark](score-scale.md).

[Score ingestion](score-ingestion.md) measures incoming plays. These measurements start with existing scores and change the rules that apply to them.

All eight edits that trigger recalculation ran at least 4× faster at the median on both storage configurations. A rename triggers no recalculation. It took about 10 ms on both builds with memory-backed storage and was slower on the updated build in the disk tests.

**Save** ends when the service returns after persisting the change and scheduling work. **Total** starts at the same time and includes running every queued callback to completion. The weighting case calls the points pipeline directly after saving because weighting has no write endpoint. All times are milliseconds. Speedups compare total times.

The single-map, achievement and weighting cases use 160 members with 10,880 existing plays. The two point-wide changes use 32 members with 512 plays across 16 maps.

## Memory-backed PostgreSQL

| Edit | Save, before → after | Total before | Total after | Speedup | EF commands, before → after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Reweight member totals | 0.5 → 0.6 | 394.5 | 81.5 | 4.84× | 485 → 8 |
| Override one map’s curve | 3.7 → 4.4 | 925.2 | 161.4 | 5.73× | 1,776 → 30 |
| Change a point’s accuracy bonus | 2.1 → 2.3 | 2,228.3 | 377.8 | 5.90× | 4,952 → 204 |
| Regenerate score-derived curves | 1.9 → 3.4 | 4,216.9 | 728.8 | 5.79× | 9,705 → 413 |
| Change XP per pass | 11.0 → 11.1 | 1,693.9 | 78.0 | 21.70× | 1,130 → 19 |
| Change required passes | 8.9 → 10.7 | 1,290.7 | 68.3 | 18.90× | 970 → 19 |
| Rename an achievement | 10.6 → 10.2 | 10.6 | 10.2 | 1.03× | 6 → 6 |
| Require 90% accuracy | 13.7 → 16.9 | 3,235.5 | 343.4 | 9.42× | 4,536 → 91 |
| Remove the accuracy minimum | 13.0 → 16.9 | 3,252.0 | 311.9 | 10.43× | 4,536 → 91 |

Most of the gain comes after the service returns. Raising the minimum accuracy, for example, took 3.2 ms longer to accept and about 2.9 seconds less to finish. A rename used six database commands on each build and scheduled no jobs.

## Disk-backed PostgreSQL

Disk times varied widely. The baseline single-map override ranged from 1.05 to 17.59 seconds. We ran the two builds in both orders and used the median of all six measured iterations per build. Treat the ratios as measurements of these runs. For example, the baseline reweighting medians were 0.55 and 5.55 seconds. The combined median is between them.

| Edit | Save, before → after | Total before | Total after | Speedup | EF commands, before → after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Reweight member totals | 1.6 → 13.9 | 2,744.8 | 119.6 | 22.95× | 485 → 8 |
| Override one map’s curve | 4.8 → 12.6 | 1,136.7 | 156.2 | 7.28× | 1,776 → 30 |
| Change a point’s accuracy bonus | 4.0 → 29.5 | 3,728.5 | 720.9 | 5.17× | 4,952 → 204 |
| Regenerate score-derived curves | 3.2 → 27.5 | 7,083.2 | 1,665.3 | 4.25× | 9,705 → 413 |
| Change XP per pass | 10.8 → 23.5 | 1,605.6 | 97.6 | 16.45× | 1,130 → 19 |
| Change required passes | 14.6 → 24.1 | 1,336.8 | 101.1 | 13.22× | 970 → 19 |
| Rename an achievement | 11.8 → 24.4 | 11.8 | 24.4 | 0.48× | 6 → 6 |
| Require 90% accuracy | 15.3 → 26.3 | 4,328.8 | 428.8 | 10.10× | 4,536 → 91 |
| Remove the accuracy minimum | 15.2 → 21.7 | 4,497.8 | 460.3 | 9.77× | 4,536 → 91 |

Two of the individual comparisons fell below 4× for recalculation. Regenerating curves reached 3.11× when the updated build ran first. Reweighting reached 3.32× when the baseline ran first. Renaming an achievement took longer on disk in both orders. These measurements do not isolate the cause of the save latency differences.

<details>
<summary>Total times in milliseconds and speedups for each disk run</summary>

| Edit | Updated build ran first | Baseline ran first |
| --- | ---: | ---: |
| Reweight member totals | 5,548.9 → 100.0 (55.51×) | 548.4 → 165.0 (3.32×) |
| Override one map’s curve | 4,615.3 → 123.5 (37.38×) | 1,089.4 → 261.6 (4.16×) |
| Change a point’s accuracy bonus | 3,665.8 → 733.5 (5.00×) | 4,684.8 → 636.8 (7.36×) |
| Regenerate score-derived curves | 6,436.0 → 2,069.1 (3.11×) | 25,306.9 → 1,519.3 (16.66×) |
| Change XP per pass | 1,489.6 → 99.9 (14.92×) | 1,616.5 → 94.6 (17.09×) |
| Change required passes | 1,312.1 → 111.2 (11.80×) | 1,361.4 → 91.1 (14.94×) |
| Rename an achievement | 10.6 → 20.8 (0.51×) | 12.8 → 24.6 (0.52×) |
| Require 90% accuracy | 4,568.4 → 342.2 (13.35×) | 3,497.5 → 470.2 (7.44×) |
| Remove the accuracy minimum | 4,726.5 → 377.2 (12.53×) | 3,499.5 → 526.7 (6.64×) |

</details>

<details>
<summary>Individual total times in milliseconds</summary>

**Memory-backed PostgreSQL**

| Edit | Before | After |
| --- | ---: | ---: |
| Reweight member totals | 395.9 / 394.5 / 385.7 | 73.8 / 81.5 / 82.9 |
| Override one map’s curve | 914.4 / 961.7 / 925.2 | 150.1 / 161.4 / 182.4 |
| Change a point’s accuracy bonus | 2,918.6 / 2,206.7 / 2,228.3 | 381.3 / 377.8 / 358.9 |
| Regenerate score-derived curves | 4,108.7 / 4,370.6 / 4,216.9 | 699.1 / 734.9 / 728.8 |
| Change XP per pass | 2,083.9 / 1,693.9 / 1,485.9 | 69.3 / 78.0 / 97.6 |
| Change required passes | 1,684.1 / 1,290.7 / 1,262.1 | 91.6 / 60.4 / 68.3 |
| Rename an achievement | 15.6 / 10.6 / 9.7 | 10.2 / 9.7 / 12.5 |
| Require 90% accuracy | 3,275.1 / 3,235.5 / 3,231.9 | 396.4 / 343.4 / 285.7 |
| Remove the accuracy minimum | 3,342.1 / 3,239.8 / 3,252.0 | 356.1 / 311.9 / 309.5 |

**Disk, updated build first**

| Edit | Before | After |
| --- | ---: | ---: |
| Reweight member totals | 4,933.5 / 11,406.9 / 5,548.9 | 107.3 / 97.5 / 100.0 |
| Override one map’s curve | 17,586.3 / 4,615.3 / 1,176.9 | 123.5 / 137.1 / 121.4 |
| Change a point’s accuracy bonus | 3,791.2 / 3,665.8 / 3,118.3 | 720.7 / 763.3 / 733.5 |
| Regenerate score-derived curves | 6,281.0 / 6,436.0 / 6,658.2 | 1,760.0 / 2,069.1 / 5,881.2 |
| Change XP per pass | 1,461.5 / 1,489.6 / 1,633.9 | 141.5 / 99.9 / 95.4 |
| Change required passes | 1,312.1 / 1,467.9 / 1,307.2 | 133.2 / 90.0 / 111.2 |
| Rename an achievement | 9.7 / 10.6 / 10.8 | 30.0 / 13.9 / 20.8 |
| Require 90% accuracy | 4,202.2 / 4,568.4 / 11,171.0 | 391.7 / 342.2 / 320.9 |
| Remove the accuracy minimum | 4,269.1 / 4,726.5 / 8,068.7 | 435.5 / 357.4 / 377.2 |

**Disk, baseline first**

| Edit | Before | After |
| --- | ---: | ---: |
| Reweight member totals | 548.4 / 556.2 / 544.5 | 165.0 / 166.8 / 131.9 |
| Override one map’s curve | 1,089.4 / 1,045.1 / 1,096.5 | 175.4 / 261.6 / 281.9 |
| Change a point’s accuracy bonus | 4,684.8 / 3,022.8 / 7,759.6 | 636.8 / 623.7 / 721.1 |
| Regenerate score-derived curves | 27,181.6 / 25,306.9 / 7,508.1 | 1,347.8 / 1,519.3 / 1,570.5 |
| Change XP per pass | 1,594.7 / 1,811.4 / 1,616.5 | 91.0 / 94.6 / 102.1 |
| Change required passes | 1,361.4 / 1,371.4 / 1,256.4 | 128.0 / 86.1 / 91.1 |
| Rename an achievement | 12.8 / 12.8 / 16.1 | 24.6 / 29.9 / 24.2 |
| Require 90% accuracy | 3,403.9 / 3,497.5 / 4,455.5 | 470.2 / 501.2 / 465.9 |
| Remove the accuracy minimum | 3,499.5 / 3,461.2 / 5,593.5 | 526.7 / 485.0 / 579.5 |

</details>

## Where the time went

The [curve pipeline](../../../src/GuildSaber.Api/Features/PointCurves/MapPointCurvePipeline.cs) needs both members with raw plays and members with previously ranked scores. Originally, PostgreSQL checked membership after combining those two result sets. In an instrumented run on this freshly seeded database, it estimated one member, found 160 and used a nested loop. For the first page, it scanned 10,880 scores 160 times. Checking membership separately in each query let it use the player index to read an average of 68 scores per member. The separate branch for a member whose last play was deleted is unchanged.

This matters even when command counts stay flat. Before the query change, a single map override took 538 ms on disk and 525 ms on tmpfs with 30 EF commands. The updated query still uses 30 commands and took 156 ms on disk and 161 ms on tmpfs. These plans depend on database statistics and data distribution. The fixture explicitly analyzes the ranked scores, maps, map-category links and achievements after seeding. It leaves raw scores and context members to PostgreSQL’s automatic statistics collection.

[Point-wide changes](../../../src/GuildSaber.Api/Features/PointCurves/PointCurveService.cs) still process individual maps and refresh member totals at the end. Score-derived regeneration first checks eligibility and then scores the map again when its curve changes. Timings for 16 maps do not establish how long a larger guild will take.

## Workloads and checks

The larger fixture has 160 members, 128 ranked maps, 10,880 plays, two point systems, four categories and 32 achievements. It starts with ranks and member stats populated. Every member has passed the first eight maps at 80% accuracy.

- [Weighted points and a single map](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.PointEditBenchmark.cs) change the weighting multiplier between 0.90 and 0.95 and refresh both point systems without achievements. The test verifies all 800 weighted balances. A separate edit alternates the first map’s curve so each player earns 110 or 115 raw points. The checks cover selection, tied ranks and member totals.
- [Achievement edits](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.AchievementEditBenchmark.cs) alternate between 2 and 2.5 XP per pass on the first pool. Each member loses or regains four XP. This removes or restores their highest XP checkpoint. Changing the required passes between four and eight leaves everyone eligible. The test checks the saved definition, queued job count, context XP, category XP and progress after every edit.
- [Ranked map criteria](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.MapEditBenchmark.cs) start with a submitted proposal. Accepting a 90% minimum invalidates all 320 ranked scores for one map. Removing it restores them. Checks cover invalidation reasons, selection, ranks, pass counts, both point systems, achievements and XP.

The [point-wide curve fixture](../../../tests/GuildSaber.Common.UnitTests/Features/Guilds/MemberStatsPipelineTests.PointEditBenchmark.cs) uses a separate context with 32 players who each passed 16 maps, for 512 plays. Changing the accuracy bonus between 25% and 50% reranks all maps. Changing the runner-up rewards regenerates the score-derived curves and reranks them. The test checks the three benchmark accuracies on every map, the top three rewards and member progression. The timing excludes the initial history imports.

## Reproduce

The baseline uses production code from `5a392321` on `feature/backend-update-refactor`. The [updated build](score-review.md#measured-revisions) included the curve membership query change. Both ran in .NET 11 Release on the same laptop with a dedicated PostgreSQL 19.0 container, pooling, `fsync`, `synchronous_commit` and `full_page_writes` enabled. Each pair used one server, with either a Docker volume or a tmpfs mounted at `/var/lib/postgresql`. Each build ran one warm-up (iteration 0) and three measured iterations per run. The memory-backed comparison ran the baseline first and uses the median of iterations 1–3. Command counts cover the full operation and exclude transaction control. One EF command can contain multiple SQL statements.

The timers exclude setup, validation of results, network calls to providers, HTTP routing, authorization, proposal preparation, voting and time waiting behind unrelated jobs. The fixtures run one at a time. Timings depend on the machine, database load and distribution of scores.

From the repository root, compare the unchanged backend plus the small benchmark fixtures with the current checkout, which includes later fixes. The [test guide](../../../tests/GuildSaber.Common.UnitTests/README.md) explains how to set `GUILDSABER_TEST_POSTGRES` to share an isolated server across the two runs. Otherwise each run starts a dedicated test container with default storage. For the memory-backed comparison use a PostgreSQL 19.0 container with `--tmpfs /var/lib/postgresql:rw,size=768m` and set `GUILDSABER_TEST_POSTGRES` to its connection string.

```bash
baseline=$(mktemp -d)
git archive b2dc1a5c | tar -xf - -C "$baseline"

measure_edits() (
    cd "$1" || exit 1
    project=tests/GuildSaber.Common.UnitTests
    dotnet build -c Release -p:OpenApiGenerateDocuments=false "$project" || exit 1
    GUILDSABER_TEST_CONTAINERS=true GUILDSABER_BENCHMARK=1 \
        dotnet "$project/bin/Release/net11.0/GuildSaber.Common.UnitTests.dll" \
        --output Detailed --no-ansi --maximum-parallel-tests 1 \
        --treenode-filter '/*/*/MemberStatsPipelineTests/Benchmark*Edits'
)

# Run the memory-backed pair in this order.
measure_edits "$baseline"
measure_edits "$PWD"

# For the disk comparison use a disk-backed server and run both orders.
# measure_edits "$PWD"
# measure_edits "$baseline"
# measure_edits "$baseline"
# measure_edits "$PWD"
```
