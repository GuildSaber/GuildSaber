# Lock ranked score writes by map

Ranked-score writes use PostgreSQL transaction-scoped advisory locks so API instances coordinate without blocking
unrelated maps. Acquire any player locks first, then shared locks on the affected contexts in ascending context ID
order, then locks on the ranked maps in ascending map ID order. Read map requirements and score candidates after
taking the locks so a waiting writer sees committed changes.

Clearing rankings or deleting a context takes one exclusive lock on that context. This waits for active map writers
and blocks new ones until the transaction ends. Locking each map separately can exhaust PostgreSQL's shared lock
table in large contexts, even when requests acquire the locks in batches.

The [rank update pipeline](../../src/GuildSaber.Api/Features/RankedScores/Pipelines/RankedScoreUpdateRankPipeline.cs)
uses separate two-integer keys for players and contexts and negative bigint keys for maps. Deploy the shared
context lock to all writers before relying on the exclusive lock for removal.

## Point curve publication

Curve publishers take a shared row lock on the point before reading its policy and keep it through publication.
Settings edits use `FOR NO KEY UPDATE` on that point before comparing settings or clearing overrides. This lets
different maps publish concurrently and prevents a publisher from restoring an override under an obsolete policy.

Score-derived publication takes the advisory map locks first because its benchmarks depend on ranked scores.
Manual edits take the point lock first and then `FOR KEY SHARE` on the map row to prevent deletion. Holding the map
row while waiting on the point could block a synchronized removal whose first map is already being deleted.

## History imports

Live scoring, map edits and dense rank updates take exclusive map locks. With deferred history ranks enabled, a history batch can share those map locks with other players because it only changes its own player's ranked scores. It takes an exclusive player lock before locking maps. Inline scorers take a shared player lock first. This also coordinates with membership removal.

A history batch that changes a selected point-giving score records the map ID in `PendingMapRanks` in the same transaction. Each map has at most one outstanding refresh across all points. The [rank refresh pipeline](../../src/GuildSaber.Api/Features/RankedScores/Pipelines/PendingMapRankPipeline.cs) takes exclusive map locks before deleting those records, computes dense ranks from current selections and commits both changes together. Competing imports either contribute to that refresh or leave a new record. A failed refresh leaves its records for retry.

Deferral is opt-in. Rank values can be zero or out of date between the two commits. Point totals and their pass counts use selected valid or accepted scores. An achievement counts a qualifying map once when any attached point has an eligible play, even if another play is selected. Neither calculation uses stored map positions, so XP can update before ranks. See the [concurrent import measurements](../agents/research/score-concurrency.md).
