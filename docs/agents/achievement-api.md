# Achievement API

The context owns achievement definitions, prerequisite groups, named lines, and profile defaults. An achievement line orders checkpoints for display. Prerequisite groups determine which achievements a player can earn. Discord, the mod, and the website use the server's progress projection to find the current and next checkpoints.

## Routes

Paths in the context table start with `/contexts/{contextId}`. Authoring operations require the existing ranking-team or guild-leader permission for that context. Player-facing reads support optional authentication to resolve hidden-achievement visibility.

| Method and path | Access | Response or operation |
| --- | --- | --- |
| `GET /achievements` | Player-facing | Visible achievement definitions in this context. |
| `GET /achievement-lines` | Player-facing | Line summaries and the optional `mainLineId`. Use `includeCheckpoints=true` to include public checkpoint IDs in line order. |
| `GET /achievement-lines/{lineId}` | Player-facing | A line with its ordered checkpoints and inline visible achievement definitions. |
| `GET /achievement-configuration` | Authoring | Full definitions, ordered line definitions, and profile defaults in one response for the editor. |
| `GET /achievements/{achievementId}/definition` | Authoring | Full achievement definition for editing. |
| `POST /achievements` | Authoring | Create from a complete definition. Return `201` with the saved definition and the authoring detail URL. |
| `PUT /achievements/{achievementId}` | Authoring | Replace the editable definition and return the saved result. |
| `PUT /achievements/{achievementId}/cover` | Ranking team | Upload a square static PNG as multipart `file`. Return `204`. |
| `DELETE /achievements/{achievementId}` | Authoring | Delete the achievement or return an actionable conflict. |
| `GET /achievement-lines/{lineId}/definition` | Authoring | Full line definition with ordered achievement IDs for editing. |
| `POST /achievement-lines` | Authoring | Create a line and return `201` with its definition and the authoring detail URL. |
| `PUT /achievement-lines/{lineId}` | Authoring | Replace its name and ordered checkpoint list in one transaction. |
| `PUT /achievement-lines/{lineId}/cover` | Authoring | Upload a square static PNG as multipart `file`. Return `204`. |
| `DELETE /achievement-lines/{lineId}` | Authoring | Delete the line or return an actionable conflict. |
| `GET`, `PUT /achievement-profile` | Authoring | Read or replace the optional `mainLineId` and ordered default profile items. |
| `PUT /achievement-profile/main-line` | Authoring | Send `mainLineId` and `expectedMainLineId`, using `null` for no line. A conflicting change returns `409` unless the requested line is already current. |
| `PUT /achievement-profile/items` | Authoring | Replace the ordered default items while preserving the main line. |
| `GET /members/{playerId}/achievement-progress` | Player-facing | Read a member's main line and effective profile item progress. |
| `GET /members/@me/achievement-progress` | Authenticated member | Read the caller's progress. |
| `GET /members/@me/achievement-progress/discord` | Bot only | Read earned checkpoints and Discord role eligibility, including earned hidden achievements. |
| `GET /members/{playerId}/achievement-progress/lines/{lineId}` | Player-facing | Read member progress for every checkpoint in one line, including anonymous hidden slots in order. |
| `GET /members/{playerId}/achievement-progress/achievements/{achievementId}` | Player-facing | Read member progress for one visible achievement. |
| `GET /members/{playerId}/achievement-progress/achievements` | Player-facing | Read member progress for the context's visible achievements. |
| `GET`, `PUT`, `DELETE /members/@me/achievement-profile` | Authenticated member | Read the personal selection, replace it, or restore context defaults. |

Use the top-level `GET /achievements/{achievementId}` for direct links and `GET /achievements/{achievementId}/playlist` for map-based achievement playlists. A missing context, resource, or context membership returns `404` once the request passes authorization. Player-facing lookups return the same `404` for an achievement the viewer cannot see.

## Achievement reads and writes

`AchievementView` and `AchievementEdit` start with `id`, `contextId`, and `info`, followed by the requirement and settings. The player view resolves prerequisite references with viewer visibility. The editor receives complete prerequisite groups with their saved IDs. Writes accept the same editable fields at the top level and assign group IDs for new or changed groups. For replacement requests, omitted optional settings reset to their documented defaults.

```json
{
  "info": { "name": "Prestige 20", "color": -16711936 },
  "requirement": {
    "type": "XpThreshold",
    "requiredXp": 1000,
    "requiredXpCategoryId": 4
  },
  "discordBindings": { "roleId": "987654321098765432" },
  "hideUntilEarned": false,
  "excludeFromRankedMaps": true,
  "completionReward": {
    "amount": 20,
    "categoryId": 9
  },
  "prerequisiteGroups": [
    { "requiredCount": 1, "achievementIds": [19] },
    { "requiredCount": 2, "achievementIds": [71, 72, 73] }
  ]
}
```

- `info.name` uses the existing 32-character limit. `info.color` is an ARGB integer. When `discordBindings` is present, `discordBindings.roleId` is the Discord role to award on completion, serialized as a string. Omit `discordBindings` or set it to `null` on a replacement to clear the role. `hideUntilEarned` defaults to `false`.
- `excludeFromRankedMaps` defaults to `false`. Set it to `true` to omit the achievement from ranked map summaries even after a player earns it. The prestige example stays visible in the achievement catalog and on its lines. Progress and XP are unchanged. Preserve both flags when replacing a definition.
- Requirements use the `type` variants `DiffStar`, `AccStar`, `RankedMapList`, `XpThreshold`, and `Milestone`. `PUT` retains the existing requirement type. Milestone eligibility comes from its prerequisite groups.
- Pass variants accept `requiredPassCount`, an optional `categoryFilter` that defaults to `AllMaps`, and optional `perPassXp`. Star variants also include `minStar` and optional `maxStar`, with an inclusive minimum and an exclusive maximum. The category filter variants are `AllMaps`, `Uncategorized`, `AnyTagged`, `AnySelected`, and `AllSelected`. The last two require a nonempty list of distinct category IDs from the context.
- A point-giving ranked score qualifies when valid or moderator-accepted, regardless of which context point system produced it. Count each eligible ranked map once per achievement. Per-pass XP credits the context once and each matching category once, even while that achievement's prerequisites are unmet. The existing ranked-map proposal workflow owns explicit map-list membership.
- An omitted `requiredXpCategoryId` selects the context balance. The optional completion reward credits the context once while the achievement is earned. Its optional `categoryId` adds the same amount to that category and can differ from the requirement's XP category. XP is calculated from current qualifying data.
- All prerequisite groups are required. Each group specifies a count from one through the number of distinct achievement IDs in that group. Saved definitions include the server-assigned group ID used by deletion conflicts. Validate the references and the count in the definition write. References stay in the context and cannot point to the achievement itself. The author can construct more complex graphs by combining groups across achievements.

## Hidden achievements and line reads

A hidden achievement becomes visible when the **requesting viewer** has earned it in the context. For a public member profile, the subject's progress chooses the current and next checkpoints, and the viewer's earned state decides what to reveal. Guests can see ordinary achievements. Authorized authoring reads can see all definitions. Losing an earned achievement on a rebuild hides it again for that viewer.

The line detail returns every checkpoint in authored order. Each visible checkpoint embeds the same player-facing achievement object as the direct achievement read. Prerequisites are references, which keeps expansion limited to the line's own achievements. One request loads the line and its achievement details.

```json
{
  "id": 5,
  "name": "Main",
  "checkpoints": [
    { "type": "Visible", "achievement": { "id": 19, "info": { "name": "Level 19" } } },
    { "type": "Hidden" }
  ]
}
```

The visible object above is abbreviated. A hidden checkpoint exposes only its place in the order and its `type`. Apply the same projection to hidden current and next checkpoints. Omit hidden achievements from public catalogs and standalone profile items. Prerequisite progress may expose an anonymous dependency and group totals. Each hidden reference uses the anonymous shape.

Apply visibility consistently to ranked-map responses, achievement playlists, and public map-proposal snapshots. For a proposal snapshot, return an achievement reference publicly only when its live definition exists and is visible. Ranking editors can read complete snapshots on `GET /contexts/{contextId}/map-requests/{threadId}/proposals/{proposalId}/definition`, subject to the proposal's existing visibility rules. Return cover URLs only for visible achievements. Direct CDN access continues to follow the existing asset policy. Bypass shared caching for viewer-dependent responses. Any private cache must refresh when the viewer's earned state or achievement visibility changes.

## Lines, progress, and profiles

- Line writes use `{ name, achievementIds }`. The array is ordered, and each listed achievement appears once within a line. An achievement can appear in multiple lines. Profile items are an ordered union of `{ "type": "Achievement", "achievementId": ... }` and `{ "type": "Line", "lineId": ... }`.
- A line can have a cover at `achievement-lines/{lineId}/cover.png`. The mod downloads playlists for visible map-based checkpoints into the line's folder. Checkpoint ranges use authored positions. Unrestricted downloads also include standalone playlists at the context root. A missing line cover leaves the folder with its default appearance.
- For a member's line, `current` is the furthest earned checkpoint. `next` is the immediately following authored checkpoint, or the first checkpoint if the member has earned none. A line can therefore have no current checkpoint, no next checkpoint, or both if it is empty. Members with zero progress still get a first checkpoint where one exists.
- A visible next checkpoint includes typed requirement progress and unsatisfied prerequisite groups. XP progress provides `currentXp` and `requiredXp` in the selected balance. Pass progress provides the player's pass count, the count required to earn the achievement, and the total number of matching maps. Groups provide the earned and required counts plus visibility-filtered references for unearned prerequisites. A milestone uses its groups for progress.
- The main line can return `nextXpStart` for the next XP checkpoint. It comes from the closest earlier earned and viewer-visible checkpoint with a lower threshold in the same balance. The card uses zero when there is no such checkpoint.
- Discord `/progress` opens on the main line or on the line picker when none is configured. Players can switch lines, page through their checkpoints, or inspect an individual visible achievement. A map pool's completion count stays visible after the achievement is earned.
- Discord `/me` displays the main checkpoint above the divider. An active XP bar labels the total XP at both ends and the progress within that range. When the XP target is met, a completion cue replaces the bar and the card shows any prerequisite still needed. The lower card renders up to four profile items in the player's order.
- Public Discord responses use guest visibility. Private responses use the requesting player's earned achievements to resolve hidden details.

### Editing a personal profile

Use `GET /contexts/{contextId}/members/@me/achievement-profile` to load the ordered `items` and `usesDefaults`. For the available choices, fetch `GET /contexts/{contextId}/achievement-lines` and `GET /contexts/{contextId}/achievements` as the signed-in member. Members can select a visible achievement before earning it. A hidden one becomes selectable only after they earn it.

Send the complete selection to the personal profile URL with `PUT`. For example, a player can place a line above a standalone achievement.

```json
{ "items": [{ "type": "Line", "lineId": 5 }, { "type": "Achievement", "achievementId": 19 }] }
```

Items must be distinct and belong to this context. An invalid selection returns `400` and leaves the previous selection intact. If a member loses a hidden achievement, subsequent reads omit that standalone item. A replacement keeps only the submitted items.

Members inherit the defaults until they save their own list. `PUT { "items": [] }` hides all optional items. `DELETE` restores inheritance. Both operations return `204` and leave the context's main line unchanged. One `MemberAchievementProfile` row records a personal selection, even an empty one.

## Validation, deletion, and OpenAPI

- Apply the [API coding standards](../../CODING_STANDARDS.md#api). Use the feature's `Endpoints`, `Requests`, `Responses`, and expandable `Mappers`. Scope reads and writes to the context before shaping the response. Project line details with batched or composed queries so query count stays bounded as checkpoints grow.
- Use stable operation names, strong IDs, and closed request and response families with required `type` discriminators and documented wire values. Give the new line ID route binding and JSON conversion consistent with achievement IDs and register its schema. Inspect the generated OpenAPI variants, optional defaults, numeric and string ID encodings, error bodies, and representative generated client types.
- Use typed service results and `ValidationProblem` with field paths for invalid values or references. Use `409 application/problem+json` for referenced deletions. The `dependencies` array identifies dependent prerequisite groups, line checkpoints, and context default profile items. Category deletion conflicts identify map pools, XP thresholds, and completion rewards that use the category. Existing problem codes and the `references` and `mapPoolReferences` fields remain available.
- Deleting a line clears its main-line selection. Personal pins to a deleted achievement or line are removed atomically with the target after checking authoring conflicts. Context default items stay under editor control and block deletion until edited. A rolled-back delete preserves all preferences and definitions.
- Queue progress refreshes after a committed write that changes qualification or rewards. Document that a successful definition write saves configuration and that the progress projection refreshes in the background. Line, profile, and visibility edits use the stored progress with the updated presentation configuration.

## Legacy import

The importer owns definitions and lines it creates with legacy IDs. A saved edit to a line or an imported rule keeps that part under editor control on future imports. The importer reconciles its own generated predecessor groups as the legacy levels change. Existing records without legacy IDs keep their current ownership and content.

## Acceptance checks

1. A guest and an unearned viewer see an anonymous slot inside an ordered line. An earned viewer sees the full achievement in the same slot. One request returns all visible checkpoint details.
2. Direct reads, ranked-map responses, proposal snapshots, playlists, profile items, and prerequisite references respect the same visibility rule. Authoring reads still carry the IDs and definitions needed to edit the graph.
3. A player with no progress sees the first checkpoint. An XP line returns the right balance for its next visible threshold. A milestone exposes unmet prerequisite groups as progress.
4. Reordering checkpoints or switching the main line takes one edit and preserves the authored prerequisite groups. A definition with independent threshold and completion reward categories round-trips in the editor.
5. Deletion conflicts identify the references to resolve. Successful deletion cleans up the corresponding personal pins. Profile inheritance and an explicitly empty custom list round-trip independently.
6. The generated OpenAPI and client types express rule, checkpoint, profile item, and deletion conflict variants with the same shapes serialized by the API.
