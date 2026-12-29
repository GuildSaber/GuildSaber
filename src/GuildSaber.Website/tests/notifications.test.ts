import { QueryClient, QueryObserver } from "@tanstack/react-query"
import assert from "node:assert/strict"
import { test } from "node:test"
import type { NotificationSummary } from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { resetStaleSession } from "../src/features/auth/queries/session.ts"
import {
  notificationFeedOptions,
  notificationsKey,
  notificationSummaryOptions,
  requireInboxOwner,
} from "../src/features/notifications/queries/inbox.ts"
import {
  notificationGuidance,
  notificationTitle,
  unreadInGuild,
  unreadLabel,
} from "../src/features/notifications/utils/display.ts"

const summary: NotificationSummary = {
  playerId: 7,
  unreadCount: "4",
  latestId: "9007199254740993",
  guilds: [
    {
      guildId: 1,
      guildName: "Challenge Saber",
      unreadCount: 1,
      latestId: "9007199254740993",
    },
    { guildId: 2, guildName: "Tech Clan", unreadCount: "3", latestId: "1" },
  ],
}

test("the inbox counts all guilds, including a refusal outside the joined guild list", () => {
  assert.equal(unreadInGuild(undefined), 0)
  assert.equal(unreadInGuild(summary), 4)
  assert.equal(unreadInGuild(summary, 1), 1)
  assert.equal(unreadInGuild(summary, 2), 3)
  assert.equal(unreadInGuild(summary, 3), 0)

  assert.equal(unreadLabel(1), "1 unread notification")
  assert.equal(unreadLabel(4), "4 unread notifications")

  assert.equal(
    notificationTitle("GuildApplicationRefused"),
    "Application refused",
  )
  assert.equal(
    notificationTitle("GuildApplicationAccepted"),
    "Application accepted",
  )
})

test("moderation notifications explain when players can return to the guild", () => {
  assert.equal(
    notificationTitle("GuildMemberKicked"),
    "Removed from this guild",
  )
  assert.equal(notificationTitle("GuildMemberBanned"), "Banned from this guild")
  assert.equal(notificationTitle("GuildMemberUnbanned"), "Guild ban lifted")

  assert.match(
    notificationGuidance("GuildMemberBanned") ?? "",
    /can’t join or apply while the ban is in effect/,
  )

  for (const kind of ["GuildMemberKicked", "GuildMemberUnbanned"] as const) {
    assert.match(notificationGuidance(kind) ?? "", /join or apply again/)
  }

  assert.equal(notificationGuidance("GuildApplicationAccepted"), undefined)
})

test("refreshing the inbox covers every filter and the summary for the current player only", async () => {
  const client = new QueryClient()
  const filters = { unreadOnly: false, pageSize: 20 }
  const summaryKey = notificationSummaryOptions(7).queryKey
  const all = notificationFeedOptions(7, filters).queryKey
  const unread = notificationFeedOptions(7, {
    ...filters,
    guildId: 1,
    unreadOnly: true,
  }).queryKey
  const otherPlayer = notificationFeedOptions(8, filters).queryKey

  try {
    client.setQueryData(summaryKey, summary)
    for (const key of [all, unread, otherPlayer]) {
      client.setQueryData(key, { pages: [], pageParams: [] })
    }
    assert.equal(client.getQueryCache().getAll().length, 4)

    await client.invalidateQueries({ queryKey: notificationsKey(7) })

    assert.equal(client.getQueryState(summaryKey)?.isInvalidated, true)
    assert.equal(client.getQueryState(all)?.isInvalidated, true)
    assert.equal(client.getQueryState(unread)?.isInvalidated, true)
    assert.equal(client.getQueryState(otherPlayer)?.isInvalidated, false)
  } finally {
    client.clear()
  }
})

test("the feed preserves large notification IDs and stops at the last page", () => {
  const { initialPageParam, getNextPageParam } = notificationFeedOptions(7, {})
  const cursor = "9007199254740993"
  const first = { playerId: 7, data: [], nextBeforeId: cursor }
  const last = { ...first, nextBeforeId: null }

  assert.equal(initialPageParam, undefined)
  assert.equal(getNextPageParam(first, [first], undefined, [undefined]), cursor)
  assert.equal(
    getNextPageParam(last, [first, last], cursor, [undefined, cursor]),
    undefined,
  )
})

test("the inbox clears a stale session only for a different owner or a 401", () => {
  const client = new QueryClient()
  const key = getPlayerExtendedAtMeQueryKey()
  const session = { player: { id: 7 } }

  try {
    client.setQueryData(key, session)
    assert.equal(requireInboxOwner({ data: summary }, 7, client), summary)
    assert.throws(() =>
      requireInboxOwner(
        { response: new Response(null, { status: 500 }) },
        7,
        client,
      ),
    )
    assert.deepEqual(client.getQueryData(key), session)

    assert.throws(() =>
      requireInboxOwner({ data: { ...summary, playerId: 8 } }, 7, client),
    )
    assert.equal(client.getQueryData(key), undefined)

    client.setQueryData(key, session)
    assert.throws(() =>
      requireInboxOwner(
        { response: new Response(null, { status: 401 }) },
        7,
        client,
      ),
    )
    assert.equal(client.getQueryData(key), undefined)
  } finally {
    client.clear()
  }
})

test("a confirmed account change hides the old inbox even if the session refresh fails", async () => {
  const client = new QueryClient()
  const key = getPlayerExtendedAtMeQueryKey()
  const session = { player: { id: 7 } }

  client.setQueryData(key, session)

  const observer = new QueryObserver(client, {
    queryKey: key,
    staleTime: Infinity,
    retry: false,
    queryFn: () => Promise.reject(new Error("Offline")),
  })
  const unsubscribe = observer.subscribe(() => undefined)

  try {
    const refresh = resetStaleSession(client, 7)

    assert.equal(client.getQueryData(key), undefined)

    await refresh

    assert.equal(client.getQueryState(key)?.status, "error")
    assert.equal(client.getQueryData(key), undefined)

    // The old account's other request may complete after the new account has signed in.
    const current = { player: { id: 8 } }

    client.setQueryData(key, current)
    await resetStaleSession(client, 7)

    assert.deepEqual(client.getQueryData(key), current)
  } finally {
    unsubscribe()
    client.clear()
  }
})
