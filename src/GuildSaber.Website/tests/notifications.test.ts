import assert from "node:assert/strict"
import { test } from "node:test"
import { QueryClient, QueryObserver } from "@tanstack/react-query"
import type { NotificationSummary } from "../src/client/types.gen.ts"
import { departureRequest, isJoined } from "../src/features/guilds/membership.ts"
import {
  notificationGuidance,
  notificationTitle,
  requireInboxOwner,
  resetStaleSession,
  unreadInGuild,
  unreadLabel,
} from "../src/features/notifications/notifications.ts"

const summary: NotificationSummary = {
  playerId: 7,
  unreadCount: "4",
  latestId: "9007199254740993",
  guilds: [
    { guildId: 1, guildName: "Challenge Saber", unreadCount: 1, latestId: "9007199254740993" },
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
  assert.equal(notificationTitle("GuildApplicationRefused"), "Application refused")
  assert.equal(notificationTitle("GuildApplicationAccepted"), "Application accepted")
})

test("moderation notifications explain when players can return to the guild", () => {
  assert.equal(notificationTitle("GuildMemberKicked"), "Removed from this guild")
  assert.equal(notificationTitle("GuildMemberBanned"), "Banned from this guild")
  assert.equal(notificationTitle("GuildMemberUnbanned"), "Guild ban lifted")
  assert.match(notificationGuidance("GuildMemberBanned") ?? "", /can’t join or apply while the ban is in effect/)
  for (const kind of ["GuildMemberKicked", "GuildMemberUnbanned"] as const) {
    assert.match(notificationGuidance(kind) ?? "", /join or apply again/)
  }
  assert.equal(notificationGuidance("GuildApplicationAccepted"), undefined)
})

test("a session change in another tab cannot put a different player's inbox in this player's cache", () => {
  let refreshes = 0
  const refresh = () => {
    refreshes += 1
  }
  assert.equal(requireInboxOwner({ data: summary }, 7, refresh), summary)
  assert.equal(refreshes, 0)
  assert.throws(() => requireInboxOwner({ data: summary }, 8, refresh))
  assert.throws(() => requireInboxOwner({ response: new Response(null, { status: 401 }) }, 7, refresh))
  assert.equal(refreshes, 2)
  assert.throws(() => requireInboxOwner({ response: new Response(null, { status: 500 }) }, 7, refresh))
  assert.equal(refreshes, 2)
})

test("a confirmed account change hides the old inbox even if the session refresh fails", async () => {
  const client = new QueryClient()
  const key = ["session"]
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
    const refresh = resetStaleSession(client, key, 7)
    assert.equal(client.getQueryData(key), undefined)
    await refresh
    assert.equal(client.getQueryState(key)?.status, "error")
    assert.equal(client.getQueryData(key), undefined)

    // The old account's other request may complete after the new account has signed in.
    const current = { player: { id: 8 } }
    client.setQueryData(key, current)
    await resetStaleSession(client, key, 7)
    assert.deepEqual(client.getQueryData(key), current)
  } finally {
    unsubscribe()
    client.clear()
  }
})

test("setup and guild shortcuts include joined members and legacy founders only", () => {
  assert.equal(isJoined(), false)
  assert.equal(isJoined({ joinState: "Joined", permissions: "None" }), true)
  assert.equal(isJoined({ joinState: "None", permissions: "ScoringTeam, GuildLeader" }), true)
  assert.equal(isJoined({ joinState: "None", permissions: "None" }), false)
  assert.equal(isJoined({ joinState: "None", permissions: "MemberTeam" }), false)
  for (const joinState of ["Requested", "Invited", "Refused", "Banned"] as const) {
    assert.equal(isJoined({ joinState, permissions: "GuildLeader" }), false)
  }
})

test("departures distinguish pending applications from memberships and preserve timestamp precision", () => {
  const editedAt = "2026-12-12T03:12:34.123456Z"
  const applicant = { joinState: "Requested", permissions: "None", editedAt } as const
  assert.deepEqual(departureRequest(applicant), { type: "Withdraw", expectedEditedAt: editedAt })
  for (const permissions of ["None", "MemberTeam, RankingTeam"]) {
    assert.deepEqual(departureRequest({ joinState: "Joined", permissions, editedAt }), {
      type: "Leave",
      expectedEditedAt: editedAt,
    })
  }
})

test("leaders, legacy founders and inactive members have no departure action", () => {
  const editedAt = "2026-12-12T03:12:34.123456Z"
  for (const joinState of ["Joined", "None"] as const) {
    assert.equal(departureRequest({ joinState, permissions: "RankingTeam, GuildLeader", editedAt }), undefined)
  }
  for (const joinState of ["None", "Invited", "Refused", "Banned"] as const) {
    assert.equal(departureRequest({ joinState, permissions: "None", editedAt }), undefined)
  }
})
