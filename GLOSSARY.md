# GuildSaber

GuildSaber ranks Beat Saber maps and tracks player scores and achievements for guilds.

## Language

### Players

**Player.** A GuildSaber profile that owns scores, memberships and progression. Each player signs in with one Cube Community identity. Their player ID stays the same when they sign in again or link another account.

**Active member.** A player who has joined a guild. The founder joins as guild leader when the guild is created. Guild roles grant permissions only while the membership is active.

**Linked account.** An external account associated with a player. BeatLeader and ScoreSaber identify score sources. Steam and Meta identify game platforms. Discord identifies the player to the bot.

**Platform account ID.** A Steam ID, Meta PC ID, BeatLeader native Quest ID or native ScoreSaber ID. The mod and incoming scores use this ID to find the current player. Each ID belongs to at most one player. A player can have several IDs for the same platform. A player's 19-digit native ScoreSaber ID can differ from their current ScoreSaber leaderboard ID.

**Leaderboard account ID.** The BeatLeader or ScoreSaber ID that Cube Community verifies for a player. Both services support Steam and Meta PC IDs. BeatLeader also supports native Quest IDs and ScoreSaber supports its own native IDs. BeatLeader can publish scores under a different ID linked to the same profile.

### Ranking requests

**Context.** An independently configured ranking space within a guild with its own members, ranked maps, categories, achievements, and attached points.

**Context sync.** A one-way link within a guild. The source controls categories and ranked maps. The target holds read-only copies and keeps its own achievements.

**Guild boost.** A player's tiered contribution to guild limits. The tier determines how many boost points count toward a second context.

**Category.** A classification for ranked maps within a context that can also scope achievements and XP balances.

**Map request thread.** The persistent home for proposals about a ranking in one context. A thread can have one current ranked map and retains proposal history after unranking.

**Map proposal.** A request to rank, revise, or unrank a map in a thread. A Rank proposal holds a complete definition, and an Unrank proposal targets a specific accepted ranking.

**Ranked map.** A ranking currently in effect in a context. It specifies the eligible song difficulties and play modes, score requirements, and ratings.

**Boost.** A player's active allocation that raises a map request thread's queue priority.

### Scoring

**Point.** A guild-defined scoring unit, such as CPP or CAP, with its own scoring and weighting rules. A guild can share a point across contexts. Each context scores plays using its attached points and keeps its own rankings. A point still belongs to the guild when no context uses it.

**Score verdict.** A guild's moderation decision to accept or refuse a player's score. It applies across every **context** and **point** in that guild.

**Ranked score.** A player's score as evaluated for a particular **ranked map** and **point**, using the map's requirements and the guild's **score verdict** when one exists.

**Accuracy bonus curve.** The relationship between raw accuracy and the fraction of the available accuracy bonus earned. A point has a shared curve and may use overrides for individual ranked maps.

**Accuracy benchmark.** One of the best eligible raw accuracies from distinct players in the ranked map's context, used to shape a score-derived accuracy bonus curve.

### Progression

**XP.** A player's progression value calculated from the achievement rewards they currently qualify for.

**XP balance.** A player's earned XP for an entire context or for a category within that context.

**XP reward.** An achievement rule that awards XP for qualifying ranked map passes or achievement completion. Each award contributes once to the context balance, and a per-pass award also credits each category that matches its rule.

**Per-pass XP reward.** A fixed amount of XP awarded for each matching pass in the achievement's map pool. It applies regardless of progression order or lock state.

**Completion XP reward.** A fixed amount of XP that contributes once while the achievement is completed and unlocked.

**Achievement pass.** A ranked map pass backed by any valid or moderator-accepted ranked score for a point attached to the context. Each ranked map counts as one pass per achievement completion requirement or XP reward.

**Achievement map pool.** The ranked maps eligible for an achievement's passes. A category filter can require each map to belong to any or all selected categories.

**Achievement prerequisite.** An achievement named in the requirements for another achievement. The prerequisite rule specifies how many of the selected achievements the player must earn, and can serve as the entire completion requirement.

**Hidden achievement.** An achievement whose details are revealed to a player once they have earned it.

**XP threshold achievement.** An achievement whose completion requirement is reaching a specified amount of XP in a particular balance. An ordered XP threshold achievement serves as an XP level.

**Achievement line.** A context-owned progression with a name and an ordered list of **line checkpoints**. Players can follow or display the line.

**Line checkpoint.** An achievement at a chosen position in an **achievement line**.

**Main checkpoint.** An achievement designated as a step in a context's main **achievement line**. The furthest checkpoint the player has earned in that line is their headline level.
