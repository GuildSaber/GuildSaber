import assert from "node:assert/strict"
import { test } from "node:test"
import {
  departureRequest,
  hasPermission,
  isJoined,
} from "../src/features/guilds/utils/membership.ts"

test("setup and guild shortcuts require a joined membership regardless of role", () => {
  assert.equal(isJoined(), false)
  assert.equal(isJoined({ joinState: "Joined" }), true)

  for (const joinState of [
    "None",
    "Requested",
    "Invited",
    "Refused",
    "Banned",
  ] as const) {
    const leader = {
      joinState,
      permissions: "ScoringTeam, GuildLeader",
    } as const

    assert.equal(isJoined(leader), false)
  }
})

test("guild permissions match complete roles in a comma-separated list", () => {
  const member = {
    joinState: "Joined",
    permissions: "ScoringTeam, RankingTeam",
  } as const

  assert.equal(hasPermission(member, "GuildLeader", "RankingTeam"), true)
  assert.equal(hasPermission(member, "GuildLeader"), false)
  assert.equal(hasPermission(member, "Team"), false)
  assert.equal(hasPermission(undefined, "RankingTeam"), false)
})

test("departures distinguish pending applications from memberships and preserve timestamp precision", () => {
  const editedAt = "2026-12-12T03:12:34.123456Z"
  const applicant = {
    joinState: "Requested",
    permissions: "None",
    editedAt,
  } as const

  assert.deepEqual(departureRequest(applicant), {
    type: "Withdraw",
    expectedEditedAt: editedAt,
  })

  for (const permissions of ["None", "MemberTeam, RankingTeam"]) {
    assert.deepEqual(
      departureRequest({ joinState: "Joined", permissions, editedAt }),
      {
        type: "Leave",
        expectedEditedAt: editedAt,
      },
    )
  }
})

test("leaders and inactive members have no departure action", () => {
  const editedAt = "2026-12-12T03:12:34.123456Z"

  for (const joinState of ["Joined", "None"] as const) {
    assert.equal(
      departureRequest({
        joinState,
        permissions: "RankingTeam, GuildLeader",
        editedAt,
      }),
      undefined,
    )
  }

  for (const joinState of ["None", "Invited", "Refused", "Banned"] as const) {
    assert.equal(
      departureRequest({ joinState, permissions: "None", editedAt }),
      undefined,
    )
  }
})
