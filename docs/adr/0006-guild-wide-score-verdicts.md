# Store one score verdict per guild and score

A moderator reviews a player's score on behalf of the guild, so the verdict is keyed by `(GuildId, ScoreId)`. A moderator acting from any of the guild's contexts changes that same verdict, including after a context disconnects from map and category sync. Each ranked map still evaluates its own requirements, and each point and context derives its own results.

Reopening removes the verdict. Approving, refusing, or reopening queues the underlying score once. When the score pipeline runs, it reads the current guild verdict and reapplies each map's requirements. Without a verdict, a qualifying score returns to pending on maps that require confirmation and counts immediately on maps that accept passes automatically. The existing recalculation then updates the selected scores, ranks, member points, XP, and achievements.

The legacy importer is a manager-triggered backfill for stored plays on confirmation maps in the default context. Existing verdicts take precedence. When a player repeated a score value on the same chart, the legacy leaderboard timestamp identifies the reviewed play. Reopening removes the verdict, so a deliberately repeated backfill can import it again.
