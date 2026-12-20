import assert from "node:assert/strict"
import { test } from "node:test"
import {
  contextSearch,
  defaultContextId,
  guildLink,
  mapLink,
} from "../src/features/guilds/utils/navigation.ts"
import { validateMapSearch } from "../src/features/maps/utils/leaderboardPoints.ts"

test("the declared default context takes precedence over the lowest available ID", () => {
  assert.equal(defaultContextId([{ id: 2 }, { id: 7, type: "Default" }]), 7)
  assert.equal(defaultContextId([{ id: 7 }, {}, { id: 2 }]), 2)
  assert.equal(defaultContextId([]), undefined)
})

test("guild links omit the default context and keep an explicit context until the default is known", () => {
  const root = { to: "/guilds/$guildId", params: { guildId: "1" } }
  const scoped = {
    to: "/guilds/$guildId/contexts/$contextId",
    params: { guildId: "1", contextId: "7" },
  }

  assert.deepEqual(guildLink(1), root)
  assert.deepEqual(guildLink(1, 7, 7), root)
  assert.deepEqual(guildLink(1, 7, 2), scoped)
  assert.deepEqual(guildLink(1, 7), scoped)
})

test("map links follow the map's own context and preserve large map IDs", () => {
  const map = { id: "9007199254740993", guildId: 1, contextId: "2" }

  assert.deepEqual(mapLink(map, 2), {
    to: "/guilds/$guildId/maps/$mapId",
    params: { guildId: "1", mapId: map.id },
  })
  assert.deepEqual(mapLink({ ...map, contextId: 7 }, 2), {
    to: "/guilds/$guildId/contexts/$contextId/maps/$mapId",
    params: { guildId: "1", contextId: "7", mapId: map.id },
  })
})

test("switching context clears pagination and categories without changing the original search", () => {
  const shared = {
    search: "123.0",
    pageSize: "8",
    stars: "2,7",
    scoreStatus: "Passed",
  }
  const search = Object.freeze({
    ...shared,
    page: "3",
    categories: "4,5",
    matchAnyCategory: "false",
  })

  assert.deepEqual(contextSearch(search), shared)
})

test("map search accepts a single point ID as a string", () => {
  assert.deepEqual(validateMapSearch({ point: "21" }), { point: "21" })
  assert.deepEqual(validateMapSearch({}), {})
  assert.deepEqual(validateMapSearch({ point: ["20", "21"] }), {})
  assert.deepEqual(validateMapSearch({ point: 21 }), {})
})
