import assert from "node:assert/strict"
import { test } from "node:test"
import type { Score } from "@/client"
import {
  getReplayUrl,
  shouldOpenReplayInApp,
} from "../src/features/maps/utils/replay.ts"

test("only plain primary clicks open the embedded replay viewer", () => {
  const click = {
    button: 0,
    defaultPrevented: false,
    altKey: false,
    ctrlKey: false,
    metaKey: false,
    shiftKey: false,
  }

  assert.ok(shouldOpenReplayInApp(click))
  assert.equal(shouldOpenReplayInApp({ ...click, button: 1 }), false)
  assert.equal(shouldOpenReplayInApp({ ...click, button: 2 }), false)
  assert.equal(
    shouldOpenReplayInApp({ ...click, defaultPrevented: true }),
    false,
  )

  for (const key of ["ctrlKey", "metaKey", "shiftKey", "altKey"]) {
    assert.equal(shouldOpenReplayInApp({ ...click, [key]: true }), false)
  }
})

const score = {
  id: 5,
  songDifficultyId: 12,
  baseScore: 95000,
  modifiers: "FasterSong",
  setAt: "",
  maxCombo: 200,
  isFullCombo: true,
  missedNotes: 0,
  badCuts: 0,
  devices: { hmd: null, controllerLeft: null, controllerRight: null },
  pauseStatistics: null,
  hasStatistics: false,
} as const

test("both replay viewers use the external BeatLeader score ID", () => {
  const play: Score = { ...score, type: "BeatLeader", beatLeaderScoreId: 456 }

  assert.equal(
    getReplayUrl(play, "BeatLeader"),
    "https://replay.beatleader.com/?scoreId=456",
  )
  assert.equal(
    getReplayUrl(play, "ChroViewer"),
    "https://chroviewer.com/?scoreIdBL=456",
  )
})

test("a missing BeatLeader score ID leaves both replay links unavailable", () => {
  const play: Score = { ...score, type: "BeatLeader", beatLeaderScoreId: null }

  assert.equal(getReplayUrl(play, "BeatLeader"), null)
  assert.equal(getReplayUrl(play, "ChroViewer"), null)
})

test("only ChroViewer can open a ScoreSaber replay", () => {
  const play: Score = { ...score, type: "ScoreSaber", scoreSaberScoreId: 789 }

  assert.equal(getReplayUrl(play, "BeatLeader"), null)
  assert.equal(
    getReplayUrl(play, "ChroViewer"),
    "https://chroviewer.com/?scoreId=789",
  )
})
