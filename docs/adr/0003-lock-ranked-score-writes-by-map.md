# Lock ranked score writes by map

Ranked-score writes use PostgreSQL transaction-scoped advisory locks keyed by ranked map ID so API instances coordinate without blocking unrelated maps. Acquire locks in ascending ID order before reading map requirements and score candidates, so the write uses the state that exists after any competing transaction commits. See the [rank update pipeline](../../src/GuildSaber.Api/Features/RankedScores/Pipelines/RankedScoreUpdateRankPipeline.cs).

## History imports

Live scoring, map edits and dense rank updates take exclusive map locks. With deferred history ranks enabled, a history batch can share those map locks with other players because it only changes its own player's ranked scores. It takes an exclusive player lock before locking maps. Inline scorers take a shared player lock first. This also coordinates with membership removal.

A history batch that changes a selected point-giving score records the map ID in `PendingMapRanks` in the same transaction. Each map has at most one outstanding refresh across all points. The [rank refresh pipeline](../../src/GuildSaber.Api/Features/RankedScores/Pipelines/PendingMapRankPipeline.cs) takes exclusive map locks before deleting those records, computes dense ranks from current selections and commits both changes together. Competing imports either contribute to that refresh or leave a new record. A failed refresh leaves its records for retry.

Deferral is opt-in. Rank values can be zero or out of date between the two commits. Point totals and their pass counts use selected valid or accepted scores. An achievement counts a qualifying map once when any attached point has an eligible play, even if another play is selected. Neither calculation uses stored map positions, so XP can update before ranks. See the [concurrent import measurements](../agents/research/score-concurrency.md).
