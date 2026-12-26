# GuildSaber API load test and mod review

This earlier test compared the rate-limited API at `432e6b0a` with `aec1bb7e`. Both builds rejected excess concurrent requests immediately. The [3,000-player follow-up](api-player-bursts.md) covers the current read queue and supersedes the concurrency results below. The review starts at `5a392321`, before both rate-limit commits.

**Recommendation.** Keep the default budgets. Verify the [Cloudflare origin rule](../../../src/GuildSaber.Api/README.md#cloudflare-in-front-of-traefik) on each environment before relying on per-visitor limits. For a live rollout, track 429s by route, database pool waits and request duration. Investigate shared addresses before raising a limit.

## Player experience

**All 5,000 player cycles completed on both builds with 50,000 HTTP 200 responses each.** There were no incorrect score pages, 429s, server errors or network failures in these runs. With 32 sessions running continuously, elapsed time fell from 267.3 to 135.4 seconds. Throughput rose from 187 to 369 successful requests per second, or 1.97×. SQL SELECTs fell from 224,840 to 195,104.

The mod uses five reads to start with one guild. It looks up the platform account, fetches the player and guild, then requests achievement progress and context stats in parallel. Each additional guild adds one read. An unlinked account stops after one request, a player without a guild after two. Selecting a different context needs the last two requests again. A configured custom achievement color can add one more read.

An uncached song selection adds one request for the player's scores on that hash. After a ranked pass the mod normally waits five seconds, refreshes the player, progress and context stats in parallel, then fetches the song again. It does not submit the score to this API. The timings below omit the five-second wait, game time and headset rendering.

Raw wall time per operation, in milliseconds. The first pair of columns comes from 32 cycles run one at a time. The other columns use the 5,000-player run. The p95 is the time within which 95% of observations finished.

| Operation | Single session median before → after | Single session p95 before → after | 32 active median before → after | 32 active p95 before → after |
| --- | ---: | ---: | ---: | ---: |
| Startup | 32 → 32 | 38 → 37 | 246 → 227 | 336 → 315 |
| Uncached song lookup | 87 → 29 | 94 → 34 | 621 → 213 | 875 → 311 |
| Post-pass refresh | 113 → 57 | 122 → 65 | 814 → 411 | 1,078 → 532 |
| **Full cycle** | **230 → 119** | **253 → 133** | **1,697 → 860** | **2,070 → 1,044** |

The full cycle improved most during song selection and the post-pass refresh. Startup still depends on two personal reads. At 32 continuously active sessions, context stats p95 was nearly flat at 273 ms. Achievement progress p95 rose from 223 to 248 ms while the API processed nearly twice as many requests per second. The per-request median across the mix rose from 129 to 133 ms. These measurements keep all 32 sessions busy, so the two builds see different arrival rates.

With the **same arrival rate** of 15 player cycles per second for 20 seconds, each build served 3,000 successful requests. The full cycle's p95 fell from 394 to 118 ms. Song selection fell from 151 to 31 ms, startup from 55 to 33 ms and post-pass refresh from 197 to 59 ms. At this rate, progress p95 fell from 34 to 24 ms and context stats from 44 to 30 ms.

## Repeated reads

Each row is the median of three rounds with 16 in-flight requests to the same URL from different visitors. The last column counts database SELECTs per round. Each build used the same batch size. A cache entry could expire between warm-up and measurement.

| Anonymous read | Requests per round | Before → after, successful requests/s | Before → after, p95 | SELECTs before → after |
| --- | ---: | ---: | ---: | ---: |
| Extended guild | 640 | 1,409 → 10,541 | 14.4 → 2.7 ms | 3,840 → 0 |
| Context point leaderboard | 384 | 1,682 → 8,847 | 13.3 → 3.4 ms | 768 → 2 |
| Map leaderboard with 5,000 players | 256 | 671 → 7,083 | 32.0 → 10.9 ms | 512 → 2 |
| Ranked maps, 20 per page | 256 | 82 → 2,714 | 256.8 → 65.5 ms | 1,024 → 4 |
| Playlist with 625 songs | 128 | 14 → 230 | 1,449.2 → 95.2 ms | 128 → 128 |

The extended guild was already warm. The leaderboard and map batches each paid for one database load. Waiting for that initial load accounts for much of the ranked-map list's p95. The warmed playlist made zero cover requests across the three timed batches, down from 384. The playlist still ran one database query per request. In a separate 64-request run with eight concurrent downloads and passed songs filtered out per player, p95 fell from 774 to 76 ms. These are brief bursts with high URL reuse. Logged-in traffic and unique searches have different costs.

- Guilds, ranked map lists and leaderboards use [opt-in output caching](../../../src/GuildSaber.Api/Extensions/OutputCacheExtensions.cs). The three-second window trades a small delay for fewer database reads. Requests bearing credentials or cache directives bypass it. The bot uses `no-cache` to avoid retaining a stale response for hours after a command.
- The song lookup previously compared a fixed-length database hash with a string. PostgreSQL converted the column to text and scanned 20,000 songs and 10,000 versions repeatedly across the split query. Comparing two `SongHash` values uses the existing unique index. Score responses still run per player.
- PostgreSQL previously scanned 10,000 versions for each of the 625 maps in the test playlist. Joining the pool by achievement ID let it read the versions once. Visibility and player filters still run for each download. The cover has a separate cache with a 32 MiB payload budget. The main output cache has its own 32 MiB limit.

## When requests are throttled

**The Cloudflare rule matters.** With the expected origin secret on the trusted proxy path, 50 of 50 simultaneous one-guild startups completed on the updated build. With a mismatched secret, the same players shared one edge address and only 22 finished on the first attempt. The API rejected 38 reads, and some sessions stopped before making all five requests. Four and 24 simultaneous startups sharing a normal single address each completed without a rejection in separate tests. These outcomes depend on timing.

| Updated build, requests per test | HTTP 200 | HTTP 429 | Observed behavior |
| --- | ---: | ---: | --- |
| 240 extended guild reads, one address, 8 in flight | 180 | 60 | Cache hits consumed the address budget. |
| 80 simultaneous song lookups, one address | 48 | 32 | The per-address concurrency cap applied. |
| 384 song lookups, different addresses, 192 in flight | 128 | 256 | Excess work was rejected immediately. |
| 24 anonymous curve previews, one address, 4 in flight | 15 | 9 | The expensive request budget applied. |

The first three rows repeated three times with the same acceptance counts. Each 429 carried a positive `Retry-After` and `Cache-Control: no-store`. Retrying after the indicated delay succeeded in each burst test. All overload tests completed without server errors. The accepted counts describe these bursts. Concurrency slots reopen as requests finish.

The general budget still applies to everyone sharing an address, including bot traffic and static website assets served by this process. A curve preview is a costly operation. Individual map curve PUTs use the ordinary write budget. For 10,000 updates by one player, allow around 17 minutes at ten writes per second before any remaining background work. That is a budget estimate.

The mod batches guilds and the Discord command batches playlist downloads in groups of eight. Each batch can still compete with other operations sharing an address. The mod's own HTTP client waits once for a short `Retry-After` on API reads. A second rejection reaches the caller. A failed startup offers Retry. A failed lookup can leave stats, XP previews and modifier warnings unavailable until the player changes difficulty, reselects the song or refreshes the guild. A successful empty result still uses the normal 15-minute song cache.

## Method and limits

- Release builds on one Ryzen 5 7530U machine with 16 GB of RAM. Kestrel ran on loopback with six logical processors visible to .NET 11. PostgreSQL 19 used a disposable memory-backed volume, a 100-connection application pool and 256 MiB of shared buffers. A local HTTP server simulated a CDN returning a tiny PNG after 25 ms.
- The synthetic guild had 5,000 players, one context, 10,000 ranked maps, 10,000 unranked songs, two points, four categories and 32 achievements. Five equal cohorts had 200, 600, 1,000, 1,400 or 1,800 stored plays. One million of the five million plays matched ranked maps, giving two million selected ranked-score rows. Stats and achievement progress used synthetic projections.
- A local HTTP/1.1 driver reused connections and sent the trusted proxy and Cloudflare headers to the actual API. The same simulated edge served distinct visitor addresses. The driver verified the expected map and both scores for each successful song response. It also checked the no-store directive on player score pages, progress and playlists. One quarter of players chose the same map. Other players chose a map with a score in their history.
- Each build was warmed before measurement. Except for the fixed arrival test, each worker started its next request or player cycle as soon as the previous one finished. The driver counted responses through the last body byte and measured successful requests separately from 429s. Percentiles use the nearest rank. SQL counts come from `pg_stat_statements`. The driver disabled automatic retries to expose rejections. Client retry behavior was tested separately.
- These results describe one API process with warm data, local networking and a synthetic read mix. Production TLS, proxy behavior, actual CDN traffic, score ingestion, background recalculation and other services competing for resources can change the numbers. Per-process limits still require upstream traffic controls. The mod checks used real managers and SDK code with simulated game events and HTTP responses. There was no live headset run.

## Verification

The Release API and Discord bot builds and the Debug mod build passed. All 577 backend feature tests passed against an isolated PostgreSQL 19 instance. The website client regenerated, the TypeScript check passed and all 69 website tests passed. The two OpenAPI copies matched. The only modified operation was the curve preview.

The offline mod harness passed 11 checks, including all 49 guilds loading in order with at most eight requests in flight, cancellation between batches, a successful song lookup after a 429, caching of a genuinely empty result and four requests after a clear. A separate Kestrel check exercised all seven cached routes, credential and cache directive bypasses, expiration and 400/404 responses.

## Standards

The preview endpoint needed the project's optional authentication policy to resolve Basic callers. Basic and session requests from the same player now consume one preview budget. Session-authenticated previews require the `X-GuildSaber-Request: 1` verification header. Both first-party clients supply it. The song search now keeps the domain's strong type in its database comparison.

## Spec

The mod could cache a rejected song lookup as an empty result for 15 minutes. Large guild lists and Discord playlist archives could exceed the concurrent request budget. A rejected playlist read could immediately be followed by the next download without waiting. The changes above address each case while retaining the default request limits.

**Review totals** — fixed two standards issues, primarily caller resolution for curve previews, and three behavior issues, primarily the 15-minute false negative after a failed map lookup.
