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
