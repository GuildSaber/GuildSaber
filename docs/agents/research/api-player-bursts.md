# GuildSaber capacity at 3,000 simultaneous players

**All 3,000 players finished each of the four original scenarios on `61307320`.** The previous build (`aec1bb7e`) finished a median of 213 mixed sessions before the rest encountered rate limits. The updated build finished that mix in 8.08 seconds in the median run, with individual runs ranging from 7.78 to 12.32 seconds. This is a local capacity test. The next check before a public launch is the actual proxy and server path.

For typical waits while browsing, see [player pages and leaderboards](#player-pages-and-leaderboard-browsing). That follow-up exposed a gap in how the API handled recent scores during a spike and measures the fix.

## Simultaneous arrivals

Each row represents a separate burst of 3,000 distinct players, repeated three times on each build. Retries were disabled on both. Players started together, then sent requests as their clients would. A session counted only if **every** required response had the expected status. A failed stage stopped subsequent stages. Comparing latency only for the small fraction who got through the old limits would be misleading.

| Player action | Completed before, median (range) | Completed now, every run | Median player | 95% finished by | Wall time, all three runs |
| --- | ---: | ---: | ---: | ---: | ---: |
| Half website, half mod | 213 (91–254) | 3,000 | 4.82 s | 7.59 s | 12.32 / 8.08 / 7.78 s |
| Mod startup | 103 (84–187) | 3,000 | 4.89 s | 8.26 s | 9.05 / 8.38 / 7.99 s |
| Uncached song selection | 128 in all runs | 3,000 | 3.51 s | 6.53 s | 7.22 / 6.80 / 6.74 s |
| Post-pass refresh | 109 (95–115) | 3,000 | 11.16 s | 14.06 s | 14.97 / 14.46 / 14.49 s |

```mermaid
xychart-beta horizontal
    title "Seconds for 95% of the 3,000 players to finish"
    x-axis ["Mixed launch", "Mod startup", "Song selection", "Post-pass refresh"]
    y-axis "Seconds" 0 --> 15
    bar [7.59, 8.26, 6.53, 14.06]
```

The player times are medians of the three runs' p50 and p95 measurements from the first request to the last response body. The wall times start when the driver begins dispatching the burst. The first mixed run populated session and platform caches for most players. Later runs reused many of those entries. All runs used a warmed process.

**Across 36,000 player actions on the revised build**, 126,000 requests returned HTTP 200 and 2,250 returned the expected guest-session 401. There were no 429s, unexpected statuses, network failures, timeouts or failed response checks. The previous build returned a median of 4,133 rate-limit responses per mixed burst. Multiple requests can fail for a single player.

### What the players did

- **Mixed.** 1,500 players started the mod, 750 signed-in website players opened the guild maps page and 750 guests opened the same page. This is an assumed split. The driver issued the initial 4,500 requests within 0.29 seconds. Median run p95 was 4.31 seconds for guests, 4.80 seconds for signed-in users and 7.69 seconds for mod users.
- **Website.** Session and extended guild reads ran together. Guests received a 401 for the session check, then loaded 20 public maps. Signed-in players used individual test cookies, loaded their own maps with scores and fetched the notification summary. The page used ascending difficulty, stars 0–100 and BPM 0–800. No external sign-in provider was called.
- **Mod startup.** The driver resolved a platform account, loaded the player and one extended guild, then requested context stats and achievement progress together. This produced up to 6,000 requests in flight. More guilds add more reads.
- **Song selection.** Every player requested one song by hash with their own scores. One quarter chose the same map. Other players chose a map in their play history. The driver checked the expected map and both selected scores for every success.
- **Post-pass.** All players refreshed their player record, progress and context stats in parallel, then loaded the song again. This produced **9,000 requests in flight**. Timings exclude gameplay, the mod's intentional five-second pause and any score ingestion delay.

## Additional workloads

One additional mixed burst with **5,000 distinct players** reached 7,500 simultaneous requests. All 5,000 finished, with p95 of 12.73 seconds and wall time of 13.57 seconds. This single run used the warm process from the previous tests.

A separate mixed run placed **20 players behind each of 150 addresses**. Map pages varied from 8 to 24 entries and roughly one in eleven requests for maps opened the second page. PostgreSQL committed approximately 25 unrelated single-row updates per second in the background. All 3,000 players finished, with p95 of 12.55 seconds and wall time of 13.07 seconds. The updates exercised snapshot invalidation without simulating the cost of score ingestion.

A third burst put all **3,000 players on the signed-in website**. Their 12,000 requests completed with 6,000 in flight at the peak. Player p95 was 13.60 seconds and the full run took 14.31 seconds.

## Staggered activity

This scenario modeled 3,000 people already online. Each took one action per minute for two minutes. The driver started 50 actions per second while PostgreSQL committed 25 unrelated writes per second. Each mod user selected a song once and refreshed after a pass once. Each website visitor opened the maps page twice. These were warm sessions with the same guild and default filters.

All **6,000 actions** completed. The API averaged 150 requests per second, with at most eight requests outstanding. This describes ordinary activity at the assumed pace. The synchronized bursts above exercise simultaneous demand.

| Action | Median | p95 | p99 |
| --- | ---: | ---: | ---: |
| Guest maps page | 1.1 ms | 4.6 ms | 67.1 ms |
| Signed-in maps page | 49.9 ms | 57.5 ms | 63.3 ms |
| Uncached song selection | 11.6 ms | 13.9 ms | 15.6 ms |
| Post-pass refresh | 33.2 ms | 41.5 ms | 49.4 ms |
| **All actions** | **29.6 ms** | **53.8 ms** | **61.5 ms** |

At this pace, context stats took 28.9 ms at p95 and achievement progress took 19.4 ms. These two requests run in parallel during the refresh.

## Why the spike now fits

The [earlier measurements](api-rate-limits.md) exercised 32 continuously busy sessions. The immediate 128-request ceiling caused thousands of rejections when many more players arrived together.

- [Admission and limits](../../../src/GuildSaber.Api/Setup/RateLimiting.cs) still charge the visitor before authentication. Up to 96 marked reads can run within the 128-request process limit. Waiting requests retain one of the visitor's 48 slots. At most 10,000 reads wait in arrival order, for up to 20 seconds. This leaves capacity for unrelated routes. Sign-in, write and expensive-operation budgets remain separate.
- [Context stats](../../../src/GuildSaber.Api/Features/Guilds/Members/ContextStats/ContextStatRanks.cs) combine overlapping rank requests for the same context. Each batch ranks the whole context by points and passes within each point and category, then selects the requested players. A new arrival during the query waits for the next batch. A single player uses indexed counts. Ranks stay live, with no cross-batch result cache. Small overlapping batches can cost more per player than an isolated lookup.
- [Achievement progress](../../../src/GuildSaber.Api/Features/Guilds/Members/AchievementStats/AchievementPoolCounts.cs) shares map totals across readers of the same PostgreSQL snapshot. The member, earned state and viewer visibility are evaluated for each request. The bounded cache holds up to 128 snapshots of up to 1,024 totals each. Unrelated commits can trigger a recount.
- [Ranked map pages](../../../src/GuildSaber.Api/Features/RankedMaps/RankedMapQueries.cs) fetch the requested maps first and restrict achievement and score reads to that page. A short first-page song result takes three SELECTs instead of eight. When the page is independent of the player, simultaneous requests for the first page can share the running query. The key includes the snapshot and all page parameters. Search, later pages and score-dependent filters or ordering bypass sharing. Selected scores, hidden achievements and XP stay request-specific. Separate SQL statements can still observe edits committed during an individual request.

## Operational checks

With a deliberately tiny queue and a blocked player query, a disconnected client freed its place. A full queue rejected a new read in about a millisecond. An unrelated read succeeded while the player query was blocked. The waiting request expired in 20.00 seconds. Both 429 responses carried `Retry-After: 1` and `Cache-Control: no-store`. Reads succeeded again after the block cleared. The integration tests also verify that an edit can proceed while a read waits.

The API process peaked near **1.01 GiB resident memory** during the repeated 3,000-player tests, excluding PostgreSQL and the driver. This is a measurement on this host. Allow additional memory and file descriptors for the database, proxy and other services. An upstream connection cap or a missing [Cloudflare origin rule](../../../src/GuildSaber.Api/README.md#cloudflare-in-front-of-traefik) can still reject or group players before these results are achievable. At rollout, monitor route latency, queued requests, 429s, upstream failures, memory and database pool waits. Increasing the queue alone can increase player wait times.

## Test conditions

- One Release .NET 11 API process with six logical processors visible, PostgreSQL 19 with 256 MiB shared buffers, JIT off, a 100-connection application pool and a disposable memory-backed volume. The driver and database shared a Ryzen 5 7530U machine with 16 GB of RAM. Trials with EF context pooling and automatic statement preparation gave inconsistent gains across workloads, so neither change is required.
- One guild, one context, 5,000 players, 10,000 ranked maps, 10,000 unranked songs, two points, four categories and 32 achievements on two lines. Five equal cohorts had 200, 600, 1,000, 1,400 or 1,800 stored plays. Of five million stored plays, one million were ranked, yielding two million selected ranked-score rows. Stats, achievement progress and sessions used synthetic projections.
- Node.js 24 drove HTTP/1.1 on loopback with persistent connections, a 30-second per-request deadline and a maximum of 11,000 sockets. Visitor headers passed through the trusted proxy and origin-secret checks. Each timed burst started all its flows without a worker cap below the player count. The client measured time through the last body byte and used nearest-rank percentiles. It compared response bodies for a 50-player reference sample and checked signed-in player IDs, score ownership and private response cache directives.
- The measurements cover API reads. They exclude website assets and rendering, live headsets, real TLS, Cloudflare and Traefik forwarding, external providers, score ingestion and recalculation. A differently sized server, many guilds per player, unique searches, broader achievement pools or slower storage can change the results. The [request budgets](../../../src/GuildSaber.Api/README.md#request-budgets) apply per API process.

## Verification

The Release build and all 586 backend feature tests passed. The generated OpenAPI document matched the website copy and remained unchanged. A fresh replay created five million plays, passed all 12 route checks and completed all 50 reference sessions.

## Follow-up on playlist isolation

The burst tests above preceded the dedicated playlist limit. Playlist downloads expand the entire eligible map pool, and the Discord command downloads eight at a time. A shared limit of 15 costly operations with one new token per second would slow legitimate archives. Instead, the API now limits simultaneous playlist work across achievements and visitors, in addition to the general visitor bucket.

In a separate Kestrel test, 160 playlist requests arrived from ten addresses while the handler was deliberately blocked. Sixteen reached the handler, 128 waited and 16 received HTTP 429 before authentication. An independent player read and an edit both succeeded during the block. The waiting downloads completed after release and a fresh download succeeded. All 31 focused rate-limit, playlist and client batch tests passed. This checks isolation at admission. It does not measure database contention during real downloads.

## Player pages and leaderboard browsing

The mixed launch tests above only included the maps list on the website. This follow-up models 1,500 signed-in people already browsing a guild and 1,500 people using the mod. Each player has a distinct session or mod identity. The session and guild are already known. It uses the same local dataset and API process settings as above. No retries, background writes or live provider calls were included.

- Website visitors split their clicks evenly between other players’ profiles, map leaderboards and guild point leaderboards. The website already opens a map and then requests its top ten scores. The proposed guild leaderboard requests ten entries, usually the first page and sometimes the second.
- The player page is a model of a future screen. It requests player details, context ranks and XP, achievement progress and ten recent selected point scores with their maps in parallel. There can be several point scores for one play.
- Four in five mod actions select a song. The remaining actions refresh after a clear. An uncached selection fetches scores already stored by GuildSaber in one request. The [mod](../../../src/GuildSaber.Mod/Features/RankedMap/RankedMapManager.cs) caches successful song lookups for 15 minutes. A change of difficulty for the same song can reuse the result. The five-second post-clear pause is separate from the values below.

### Waiting for data with 3,000 people online

Each cell gives **typical / 95% finished by** in milliseconds. Typical means half the actions were faster. The two example columns add 40 ms per sequential request stage for a player with a steady 40 ms round trip. Parallel requests count as a single stage. These are estimates for an established connection. Page rendering, assets, connection setup, proxy overhead and headset processing can add more time.

| Action | Local at 50 actions/s | Local at 200 actions/s | Example at 50 actions/s | Example at 200 actions/s |
| --- | ---: | ---: | ---: | ---: |
| Select a song and read stored scores | 14 / 18 | 23 / 52 | 54 / 58 | 63 / 92 |
| Open a guild point leaderboard | 7 / 8 | 10 / 30 | 47 / 48 | 50 / 70 |
| Open map details and the leaderboard | 19 / 24 | 30 / 91 | 99 / 104 | 110 / 171 |
| Open the modeled player page | 31 / 41 | 213 / 337 | 71 / 81 | 253 / 377 |
| Refresh after a clear | 40 / 55 | 232 / 388 | 120 / 135 | 312 / 468 |

At 50 actions per second everyone acted once in a minute. At 200, each website visitor acted every ten seconds and each mod user every 30 seconds. All 3,000 and 12,000 actions finished, respectively, with 5,900 and 25,800 successful HTTP requests. The driver peaked at 6 and 65 requests awaiting a response. These are one-minute samples for the stated mix.

### Simultaneous actions

Sending all 3,000 actions together generated 5,100 initial requests. On `1878fbc3`, only 1,184 and 1,014 actions completed in two runs. Player score reads bypassed the queue, used the remaining process slots and triggered 429 responses on unrelated routes. Omitting the scores panel let all 3,000 finish. Deferring the panel until the other three requests completed still left seven failures.

The four [player score routes](../../../src/GuildSaber.Api/Features/RankedScores/Http/Endpoints.cs) now use the same bounded queue as other player reads. With scores included, all 3,000 actions and 5,900 HTTP requests completed in each repeat. The two runs took 11.90 and 10.92 seconds. This mix includes 500 simultaneous player pages. It does not establish capacity for 3,000 full profiles at once.

An initial retest overlapped with code cleanup and the old API still holding database connections. The two processes together filled PostgreSQL's available connections. Observed delays reached seconds even for staggered traffic. The affected runs were repeated with the earlier instance stopped. Size the combined application pools against available database connections when deploying multiple instances or overlapping releases. All 27 rate-limit tests passed and the OpenAPI contract was unchanged.
