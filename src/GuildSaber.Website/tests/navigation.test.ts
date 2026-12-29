import assert from "node:assert/strict"
import { registerHooks } from "node:module"
import { test } from "node:test"
import {
  contextSearch,
  defaultContextId,
  guildLink,
  playerLink,
} from "../src/features/guilds/utils/navigation.ts"
import {
  profileGuildId,
  profileRedirect,
} from "../src/features/players/utils/profileNavigation.ts"

const styles = registerHooks({
  load(url, context, next) {
    return url.endsWith(".css")
      ? { format: "module", source: "", shortCircuit: true }
      : next(url, context)
  },
})

const { router } = await import("../src/router.tsx")
styles.deregister()

test("the declared default context takes precedence over the lowest available ID", () => {
  assert.equal(defaultContextId([{ id: 2 }, { id: 7, type: "Default" }]), 7)
  assert.equal(defaultContextId([{ id: 7 }, {}, { id: 2 }]), 2)
  assert.equal(defaultContextId([{}, { id: 0 }, { id: 2 }]), 0)
  assert.equal(defaultContextId([{ type: "Default" }, {}]), undefined)
  assert.equal(defaultContextId([]), undefined)
})

test("guild links omit the default context and keep an explicit context until the default is known", () => {
  const href = (contextId?: number, defaultId?: number) =>
    router.buildLocation(guildLink(1, contextId, defaultId)).href

  assert.equal(href(), "/guilds/1")
  assert.equal(href(7, 7), "/guilds/1")
  assert.equal(href(7, 2), "/guilds/1?context=7")
  assert.equal(href(7), "/guilds/1?context=7")
  assert.equal(href(0, 7), "/guilds/1?context=0")
})

test("the guild has one overview and the editor keeps its own context path", () => {
  const overview = router.matchRoutes("/guilds/1", { context: "7" }).at(-1)
  const editor = router.matchRoutes(
    "/guilds/1/contexts/7/achievement-graph",
    {},
  )

  assert.equal(overview?.routeId, "/guilds/$guildId/")
  assert.deepEqual({ ...overview.search }, { context: "7" })
  assert.equal(
    Object.hasOwn(router.routesById, "/guilds/$guildId/contexts/$contextId/"),
    false,
  )
  assert.ok(editor.at(-1)?.staticData.fullWidth)
  assert.ok(editor.every(({ routeId }) => routeId !== overview.routeId))
})

test("the guild route reads only a numeric context and leaves map filters to nuqs", () => {
  const { validateSearch } = router.routesById["/guilds/$guildId/"].options
  assert.ok(typeof validateSearch === "function")
  assert.deepEqual(
    validateSearch({ context: "3", search: "123.0", page: "2" }),
    { context: "3" },
  )

  for (const context of [undefined, "", "1.5", "-2", "abc", ["1", "2"]]) {
    assert.deepEqual(validateSearch({ context }), { context: undefined })
  }
})

test("map and player pages each have one global URL", () => {
  const routes = Object.keys(router.routesById)
  assert.deepEqual(
    routes.filter((route) => route.endsWith("/$mapId")),
    ["/maps/$mapId"],
  )
  assert.deepEqual(
    routes.filter((route) => route.endsWith("/$playerId")),
    ["/players/$playerId"],
  )
})

test("map links preserve large IDs and the selected leaderboard point", () => {
  const location = router.buildLocation({
    to: "/maps/$mapId",
    params: { mapId: "9007199254740993" },
    search: { point: "21" },
  })
  assert.equal(location.pathname, "/maps/9007199254740993")
  assert.deepEqual(location.search, { point: "21" })
})

test("a profile selects a guild the player joined or falls back to the first one", () => {
  const memberships = [{ guildId: 3 }, { guildId: 2 }]

  assert.equal(profileGuildId(memberships, "2"), 2)
  assert.equal(profileGuildId(memberships), 3)
  assert.equal(profileGuildId(memberships, "42"), 3)
  assert.equal(profileGuildId([], "3"), undefined)
})

test("a stale player ranking discards the filters scoped to it", () => {
  const search = { guild: "3", context: "9" }

  assert.deepEqual(profileRedirect(search, 1), {
    guild: undefined,
    resetFilters: true,
  })
  assert.deepEqual(profileRedirect(search, 3, { defaultId: 2 }), {
    guild: "3",
    resetFilters: true,
  })
  assert.deepEqual(profileRedirect({ guild: undefined, context: "9" }, 3), {
    guild: undefined,
    resetFilters: true,
  })
})

test("profile links keep score filters when shortening an explicit default context", () => {
  const search = { guild: "3", context: "9" }

  assert.equal(profileRedirect(search, 3), undefined)
  assert.equal(
    profileRedirect(search, 3, { activeId: 9, defaultId: 7 }),
    undefined,
  )
  assert.deepEqual(profileRedirect(search, 3, { activeId: 9, defaultId: 9 }), {
    guild: "3",
    resetFilters: false,
  })
})

test("player links share one path and carry the originating guild and non-default context", () => {
  const root = { to: "/players/$playerId", params: { playerId: "42" } }
  assert.deepEqual(playerLink(42), {
    ...root,
    search: { guild: undefined, context: undefined },
  })
  const guild = { ...root, search: { guild: "1", context: undefined } }
  const other = { ...root, search: { guild: "1", context: "7" } }
  assert.deepEqual(playerLink(42, { guildId: 1 }), guild)
  assert.deepEqual(playerLink(42, { guildId: 1, contextId: "2" }, 2), guild)
  assert.deepEqual(playerLink(42, { guildId: 1, contextId: 7 }, 2), other)
  assert.deepEqual(playerLink(42, { guildId: 1, contextId: 7 }), other)
})

test("profile search accepts a guild and context without claiming score filters", () => {
  const { validateSearch } = router.routesById["/players/$playerId"].options
  assert.ok(typeof validateSearch === "function")

  assert.deepEqual(
    validateSearch({ guild: "3", context: "4", sort: "Accuracy" }),
    { guild: "3", context: "4" },
  )
  assert.deepEqual(validateSearch({ guild: [], context: {} }), {
    guild: undefined,
    context: undefined,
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
  const { validateSearch } = router.routesById["/maps/$mapId"].options
  assert.ok(typeof validateSearch === "function")

  assert.deepEqual(validateSearch({ point: "21" }), { point: "21" })
  assert.deepEqual(validateSearch({}), {})
  assert.deepEqual(validateSearch({ point: ["20", "21"] }), {})
  assert.deepEqual(validateSearch({ point: 21 }), {})
})
