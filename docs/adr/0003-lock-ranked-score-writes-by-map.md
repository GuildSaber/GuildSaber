# Lock ranked score writes by map

Ranked-score writes use PostgreSQL transaction-scoped advisory locks keyed by ranked map ID so API instances coordinate without blocking unrelated maps. Acquire locks in ascending ID order before reading map requirements and score candidates, so the write uses the state that exists after any competing transaction commits. See the [rank update pipeline](../../src/GuildSaber.Api/Features/RankedScores/Pipelines/RankedScoreUpdateRankPipeline.cs).
