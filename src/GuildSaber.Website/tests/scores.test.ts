import assert from "node:assert/strict"
import { test } from "node:test"
import type { MapVersion, RankedMap, RankedScore } from "@/client"
import {
  requireScoreOwner,
  selectGuildMapScore,
} from "../src/features/guilds/utils/guildMapScores.ts"
import {
  leaderboardPoints,
  scorePoint,
} from "../src/features/maps/utils/leaderboardPoints.ts"
import {
  awardedPoints,
  formatAccuracy,
  formatPoints,
  formatScore,
  getAccuracy,
  scoreVersion,
} from "../src/features/maps/utils/score.ts"

const version = (
  id: number | string,
  maxScore: number | string,
): MapVersion => ({
  addedAt: "",
  order: 0,
  song: {
    id: 1,
    key: null,
    hash: "",
    uploadedAt: "",
    info: {
      name: "",
      subName: "",
      mapperName: "",
      authorName: "",
      beatSaverName: "",
    },
    stats: { bpm: 120, durationSec: 60, isAutoMapped: false },
  },
  difficulty: {
    id,
    difficulty: "Expert",
    gameMode: "Standard",
    blLeaderboardId: null,
    ssLeaderboardId: null,
    stats: {
      maxScore,
      njs: 10,
      noteCount: 200,
      bombCount: 0,
      obstacleCount: 0,
      notesPerSecond: 3,
      duration: 60,
    },
  },
})

const rankedMap: RankedMap = {
  id: "1",
  threadId: "1",
  guildId: 1,
  contextId: "2",
  info: { createdAt: "", editedAt: "" },
  requirements: {},
  rating: { diffStar: 5, accStar: 3 },
  versions: [version(11, 200000), version(12, "100000")],
  categoryIds: [],
  achievements: [],
}

const valid = {
  id: "123",
  type: "Valid",
  rank: 1,
  rawPoints: 75,
  playerId: 7,
  pointId: 20,
  rankedMapId: rankedMap.id,
  isSelected: true,
  editedAt: "",
  prevScore: null,
  effectiveScore: 102600,
  score: {
    type: "BeatLeader",
    id: 5,
    beatLeaderScoreId: 45,
    songDifficultyId: "12",
    baseScore: "95000",
    modifiers: "FasterSong",
    setAt: "",
    maxCombo: 200,
    isFullCombo: true,
    missedNotes: 0,
    badCuts: 0,
    devices: { hmd: null, controllerLeft: null, controllerRight: null },
    pauseStatistics: null,
    hasStatistics: false,
  },
} satisfies RankedScore

const pending = {
  ...valid,
  type: "Pending",
  id: "124",
  pointId: 21,
  score: { ...valid.score, id: 6, beatLeaderScoreId: 46 },
} satisfies RankedScore

test("the player score links to its own difficulty and point without borrowing another context's point", () => {
  const guild = {
    contexts: [
      { id: 1, pointIds: [10] },
      { id: 2, pointIds: [21, 20] },
    ],
    pointsLite: [
      { id: 10, name: "Other" },
      { id: 21, name: "CAP" },
      { id: 20, name: "CPP" },
    ],
  }

  assert.equal(scoreVersion(rankedMap, valid), rankedMap.versions[1])
  assert.equal(
    scoreVersion({ ...rankedMap, versions: [rankedMap.versions[0]] }, valid),
    undefined,
  )
  assert.equal(
    scorePoint(guild, { rankedMap, rankedScore: valid })?.name,
    "CPP",
  )
  assert.equal(
    scorePoint(guild, { rankedMap, rankedScore: pending })?.name,
    "CAP",
  )
  assert.equal(
    scorePoint(guild, { rankedMap, rankedScore: { ...valid, pointId: 10 } }),
    undefined,
  )
})

test("accuracy uses the matching difficulty and the raw score regardless of modifiers", () => {
  for (const [modifiers, effectiveScore] of [
    ["FasterSong", 102600],
    ["SlowerSong", "66500"],
    ["None", 95000],
  ] as const) {
    const play: RankedScore = {
      ...valid,
      effectiveScore,
      score: { ...valid.score, modifiers },
    }

    assert.equal(getAccuracy(rankedMap, play), 95)
    assert.equal(formatAccuracy(rankedMap, play), "95.00%")
  }
})

test("unavailable accuracy is distinct from a real zero", () => {
  for (const versions of [
    [],
    [version(11, 100000)],
    [version("12", 0)],
    [version(12, "NaN")],
  ]) {
    assert.equal(formatAccuracy({ ...rankedMap, versions }, valid), "–")
  }

  const accuracy = (baseScore: number | string) =>
    formatAccuracy(rankedMap, {
      ...valid,
      score: { ...valid.score, baseScore },
    })

  assert.equal(accuracy(0), "0.00%")
  assert.equal(accuracy("100000"), "100.00%")
  assert.equal(accuracy(100001), "–")
  assert.equal(accuracy(-1), "–")
  assert.equal(accuracy("NaN"), "–")
  assert.equal(accuracy(" "), "–")
})

test("malformed scores and points are not displayed as a number", () => {
  for (const value of ["", "  ", "75oops", "NaN", Infinity, -2]) {
    assert.equal(formatPoints(value), "–")
    assert.equal(formatScore(value), "–")
  }

  assert.equal(formatPoints(0), "0.00")
  assert.equal(formatPoints("75.5"), "75.50")
  assert.equal(formatScore("0"), "0")
})

test("only valid and accepted scores give points, including zero", () => {
  assert.equal(awardedPoints(valid), 75)
  assert.equal(awardedPoints({ ...valid, rawPoints: 0 }), 0)
  assert.equal(
    awardedPoints({ ...valid, type: "Accepted", rawPoints: "0" }),
    "0",
  )
  assert.equal(awardedPoints(pending), undefined)
  assert.equal(awardedPoints({ ...pending, type: "Refused" }), undefined)
  assert.equal(
    awardedPoints({
      ...pending,
      type: "Invalid",
      invalidReason: "PausedTooMuch",
    }),
    undefined,
  )
})

test("the guild row follows the map's leaderboard point order and keeps each filter's own play and replay", () => {
  const guild = {
    contexts: [
      { id: 1, pointIds: [10] },
      { id: 2, pointIds: [20, 21] },
    ],
    pointsLite: [
      { id: 10, name: "Other" },
      { id: 20, name: "CPP" },
      { id: 21, name: "CAP" },
    ],
  }
  const { contextPoints } = leaderboardPoints(guild, rankedMap.contextId, "")
  const other = { ...valid, pointId: 10 }

  for (const scores of [
    [other, pending, valid],
    [valid, other, pending],
  ]) {
    assert.equal(
      selectGuildMapScore(scores, contextPoints, "All")?.rankedScore,
      valid,
    )
    assert.equal(
      selectGuildMapScore(scores, contextPoints, "Passed")?.rankedScore,
      valid,
    )
    assert.deepEqual(selectGuildMapScore(scores, contextPoints, "Pending"), {
      rankedScore: pending,
      point: guild.pointsLite[2],
    })
    assert.equal(
      selectGuildMapScore(scores, contextPoints, "Unpassed"),
      undefined,
    )
  }

  assert.equal(selectGuildMapScore([other], contextPoints, "All"), undefined)
  assert.equal(
    selectGuildMapScore(
      [{ ...valid, isSelected: false }],
      contextPoints,
      "All",
    ),
    undefined,
  )
  assert.equal(selectGuildMapScore([], contextPoints, "Unpassed"), undefined)
  assert.equal(
    selectGuildMapScore(
      [{ ...valid, type: "Accepted" }],
      contextPoints,
      "Passed",
    )?.rankedScore.type,
    "Accepted",
  )

  const refused: RankedScore = { ...pending, type: "Refused" }
  const invalid: RankedScore = {
    ...pending,
    type: "Invalid",
    invalidReason: "NoFullCombo",
  }

  for (const score of [refused, invalid]) {
    assert.equal(
      selectGuildMapScore([valid, score], contextPoints, "Unpassed")
        ?.rankedScore,
      score,
    )
  }
})

test("a response with another player's score or an expired session is rejected before caching", () => {
  let refreshes = 0
  const refresh = () => {
    refreshes += 1
  }
  const page = {
    data: [
      { rankedMap, rankedScores: [valid, pending] },
      { rankedMap, rankedScores: [] },
    ],
  }

  assert.equal(requireScoreOwner({ data: page }, 7, refresh), page)
  assert.throws(() =>
    requireScoreOwner(
      { response: new Response(null, { status: 503 }) },
      7,
      refresh,
    ),
  )
  assert.equal(refreshes, 0)
  const mixed = {
    data: [
      ...page.data,
      { rankedMap, rankedScores: [valid, { ...pending, playerId: 8 }] },
    ],
  }

  assert.throws(() => requireScoreOwner({ data: mixed }, 7, refresh))
  assert.throws(() =>
    requireScoreOwner(
      { response: new Response(null, { status: 401 }) },
      7,
      refresh,
    ),
  )
  assert.equal(refreshes, 2)
})
