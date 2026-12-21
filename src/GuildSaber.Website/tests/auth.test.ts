import assert from "node:assert/strict"
import { test } from "node:test"
import { accountGuidance } from "../src/features/auth/utils/accountGuidance.ts"
import { resolveAuthCallback } from "../src/features/auth/utils/authCallback.ts"

test("BeatLeader is recommended only when ScoreSaber is the sole linked leaderboard", () => {
  const steamId = "76561198000000001"
  const accounts = { steamId, scoreSaberId: steamId, discordId: "123" }

  assert.equal(accountGuidance().recommendBeatLeader, false)
  assert.equal(accountGuidance({ steamId }).recommendBeatLeader, false)
  assert.equal(accountGuidance(accounts).recommendBeatLeader, true)
  assert.equal(
    accountGuidance({ ...accounts, beatLeaderId: steamId }).recommendBeatLeader,
    false,
  )
})

test("ScoreSaber-only players without a PC account still get the mod instructions", () => {
  const guidance = accountGuidance({
    scoreSaberId: "9151344419390780414",
    beatLeaderId: null,
  })

  assert.equal(guidance.recommendBeatLeader, true)
  assert.match(guidance.hint, /PC mod/)
})

test("a failed sign-in retries sign-in even when an earlier session survives", () => {
  const failure = { status: "422", error: "game_account_required" }
  assert.equal(
    resolveAuthCallback({ ...failure, type: "auth" }, true).action,
    "signIn",
  )
})

test("a missing leaderboard account explains the requirement and distinguishes creation from refresh", () => {
  const failure = { status: "422", error: "game_account_required" }
  const login = resolveAuthCallback({ ...failure, type: "auth" }, false)
  const refresh = resolveAuthCallback({ ...failure, type: "ccLink" }, true)

  assert.equal(login.action, "signIn")
  assert.equal(refresh.action, "refresh")
  assert.match(login.failure ?? "", /create your GuildSaber account/)
  assert.match(refresh.failure ?? "", /update your linked accounts/)

  for (const message of [login.failure, refresh.failure]) {
    assert.match(
      message ?? "",
      /Link BeatLeader or ScoreSaber to your Cube Community account, then try again/,
    )
  }
})

test("a successful callback still needs a GuildSaber session", () => {
  const login = { type: "auth", status: "200", error: null }
  const signedIn = resolveAuthCallback(login, true)
  assert.equal(signedIn.action, "refresh")
  assert.equal(signedIn.failure, undefined)
  const refreshed = resolveAuthCallback({ ...login, type: "ccLink" }, true)
  assert.equal(refreshed.refreshed, true)
  assert.equal(refreshed.failure, undefined)
  assert.match(
    resolveAuthCallback(login, false).failure ?? "",
    /confirm your session/,
  )
  assert.equal(
    resolveAuthCallback({ type: null, status: null, error: null }, false)
      .failure,
    undefined,
  )
})

test("account conflicts explain the cause and direct players to a GuildSaber manager", () => {
  const conflict = {
    status: "409",
    error: "account_conflict",
    reason: "game_account_in_use",
  }
  const login = resolveAuthCallback({ ...conflict, type: "auth" }, false)
  const refresh = resolveAuthCallback({ ...conflict, type: "ccLink" }, true)

  assert.equal(login.action, "signIn")
  assert.equal(refresh.action, "refresh")
  assert.match(
    login.failure ?? "",
    /already linked to another GuildSaber profile/,
  )
  assert.match(login.failure ?? "", /Contact a GuildSaber manager/)
  assert.equal(refresh.failure, login.failure)

  const message = (reason: string) =>
    resolveAuthCallback({ ...conflict, type: "ccLink", reason }, true)
      .failure ?? ""
  assert.match(
    message("profile_mismatch"),
    /does not match your current GuildSaber profile/,
  )
  assert.match(message("conflicting_links"), /different IDs/)
  assert.match(message("account_changed"), /links changed/)
  assert.match(message("unknown"), /Contact a GuildSaber manager/)
  assert.doesNotMatch(message("private details"), /private details/)
})

test("expired sessions and provider failures have different recovery guidance", () => {
  const failed = (error: string) =>
    resolveAuthCallback({ type: "ccLink", status: "401", error }, true)
  assert.match(failed("session_expired").failure ?? "", /Sign in again/)
  assert.equal(failed("session_expired").action, "signIn")
  assert.deepEqual(failed("session_changed"), failed("session_expired"))
  assert.match(
    failed("authentication_failed").failure ?? "",
    /verify your Cube Community account/,
  )
  assert.deepEqual(
    failed("unknown%q%provider+message"),
    failed("authentication_failed"),
  )
})
