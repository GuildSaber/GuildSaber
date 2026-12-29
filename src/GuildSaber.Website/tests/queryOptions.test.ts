import { QueryClient, QueryObserver } from "@tanstack/react-query"
import assert from "node:assert/strict"
import { test } from "node:test"
import type { PlayerExtended } from "@/client"
import type { PlayerScoreFilters } from "@/features/players/hooks/usePlayerScoreFilters"
import {
  clearExpiredSession,
  sessionOptions,
} from "@/features/auth/queries/session"
import {
  guildOptions,
  guildCategoriesOptions,
} from "@/features/guilds/queries/guild"
import {
  guildMapsWithScoresOptions,
  type GuildMapParams,
} from "@/features/guilds/queries/maps"
import {
  playerProgressKey,
  playerProgressOptions,
  playerScoresOptions,
} from "@/features/players/queries/ranking"
import queryClient from "@/lib/queryClient"

const viewer: PlayerExtended = {
  player: {
    id: 7,
    playerInfo: {},
    playerLinkedAccounts: {},
    playerSubscriptionInfo: {},
    platform: "PC",
    hmd: null,
    isManager: false,
  },
  members: [],
}

const ranking = { guildId: 1, contextId: 2, playerId: 3, viewer }
const filters: PlayerScoreFilters = {
  page: 1,
  sort: "Points",
  order: "Desc",
  status: "PointGiving",
  categories: [],
  matchAnyCategory: true,
}

test("guild queries wait for an ID and do not reuse another guild's data", () => {
  assert.equal(guildOptions().enabled, false)
  assert.equal(guildCategoriesOptions().enabled, false)
  assert.equal(guildOptions(2).enabled, true)
  assert.equal(guildCategoriesOptions(2).enabled, true)

  const client = new QueryClient({
    defaultOptions: queryClient.getDefaultOptions(),
  })
  const first = guildCategoriesOptions(1)
  client.setQueryData(first.queryKey, [])

  const observer = new QueryObserver(client, first)
  assert.deepEqual(observer.getCurrentResult().data, [])
  observer.setOptions(guildCategoriesOptions(2))
  assert.equal(observer.getCurrentResult().data, undefined)
  client.clear()
})

test("a delayed 401 clears only the session that made the request", () => {
  const client = new QueryClient()
  const { queryKey } = sessionOptions()
  client.setQueryData(queryKey, viewer)

  clearExpiredSession(client, 6)
  assert.deepEqual(client.getQueryData(queryKey), viewer)
  clearExpiredSession(client, 7)
  assert.equal(client.getQueryData(queryKey), null)
  client.clear()
})

test("score pagination keeps the previous page only for matching filters, ranking and viewer", () => {
  const client = new QueryClient()
  const first = playerScoresOptions(ranking, filters)
  const next = { ...filters, page: 2 }
  client.setQueryData(first.queryKey, { page: 1, data: [] })

  const observer = new QueryObserver(client, first)
  observer.setOptions(playerScoresOptions(ranking, next))
  assert.equal(observer.getCurrentResult().isPlaceholderData, true)
  assert.equal(observer.getCurrentResult().data?.page, 1)

  for (const options of [
    playerScoresOptions(ranking, { ...next, categories: [1] }),
    playerScoresOptions({ ...ranking, viewer: null }, next),
    playerScoresOptions({ ...ranking, playerId: 4 }, next),
    playerScoresOptions({ ...ranking, contextId: 5 }, next),
  ]) {
    observer.setOptions(options)
    assert.equal(observer.getCurrentResult().data, undefined)
  }

  client.clear()
})

test("guild map scores are isolated by viewer, membership, context and status", () => {
  const client = new QueryClient()
  const scope = {
    playerId: 7,
    editedAt: "2026-12-21",
    onSessionMismatch: () => assert.fail(),
    onVerified: () => assert.fail(),
  }
  const params: GuildMapParams = {
    ...filters,
    sort: "DifficultyStar",
    scoreStatus: "All",
    pageSize: 10,
    bpm: [0, 800],
    stars: [0, 100],
    search: "",
  }
  const first = guildMapsWithScoresOptions(1, params, scope)
  const next = { ...params, page: 2 }
  client.setQueryData(first.queryKey, { page: 1, data: [] })

  const observer = new QueryObserver(client, first)
  observer.setOptions(guildMapsWithScoresOptions(1, next, scope))
  assert.equal(observer.getCurrentResult().isPlaceholderData, true)

  for (const options of [
    guildMapsWithScoresOptions(2, next, scope),
    guildMapsWithScoresOptions(1, next, { ...scope, playerId: 8 }),
    guildMapsWithScoresOptions(1, next, { ...scope, editedAt: "2026-12-22" }),
    guildMapsWithScoresOptions(1, { ...next, scoreStatus: "Passed" }, scope),
  ]) {
    observer.setOptions(options)
    assert.equal(observer.getCurrentResult().data, undefined)
  }

  client.clear()
})

test("saving a player profile invalidates all viewers of that player and context only", async () => {
  const client = new QueryClient()
  const self = playerProgressOptions(ranking).queryKey
  const guest = playerProgressOptions({ ...ranking, viewer: null }).queryKey
  const other = playerProgressOptions({ ...ranking, contextId: 9 }).queryKey

  for (const key of [self, guest, other]) {
    client.setQueryData(key, null)
  }

  await client.invalidateQueries({ queryKey: playerProgressKey(3, 2) })
  assert.equal(client.getQueryState(self)?.isInvalidated, true)
  assert.equal(client.getQueryState(guest)?.isInvalidated, true)
  assert.equal(client.getQueryState(other)?.isInvalidated, false)
  client.clear()
})
