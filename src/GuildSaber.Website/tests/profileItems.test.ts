import assert from "node:assert/strict"
import { test } from "node:test"
import { achievementLineNames } from "../src/features/achievement-editor/utils/achievementLineNames.ts"
import { profileItems } from "../src/features/players/utils/profileItems.ts"

const lines = [{ id: 1, name: "Levels" }]
const achievements = [
  { id: 1, name: "First pass" },
  { id: 2, name: "Ten passes" },
]

test("a shared checkpoint lists its visible lines in catalog order", () => {
  const names = achievementLineNames([
    { id: 1, name: "Tech", checkpointIds: [10, 20] },
    { id: 2, name: "Speed", checkpointIds: [10] },
    { id: 3, name: "Empty" },
  ])

  assert.deepEqual(
    [...names],
    [
      [10, "Tech, Speed"],
      [20, "Tech"],
    ],
  )
})

test("the guild editor resolves the same labels from line definitions", () => {
  const names = achievementLineNames([
    { id: 1, name: "Tech", achievementIds: [10, 20] },
    { id: 2, name: "Speed", achievementIds: [10] },
  ])

  assert.equal(names.get(10), "Tech, Speed")
  assert.equal(names.get(20), "Tech")
})

test("pinned lines and achievements keep their order and can share an ID", () => {
  const result = profileItems(
    [
      { type: "Achievement", achievementId: 1 },
      { type: "Line", lineId: 1 },
    ],
    lines,
    achievements,
  )

  assert.deepEqual(
    result.pinned.map((pin) => pin.name),
    ["First pass", "Levels"],
  )
  assert.deepEqual(result.lines, [])
  assert.deepEqual(result.achievements, [achievements[1]])
})

test("removing the last pin leaves an empty selection with all choices available", () => {
  const result = profileItems([], lines, achievements)

  assert.deepEqual(result, { pinned: [], lines, achievements })
})

test("a missing achievement keeps its position without borrowing a line name", () => {
  const { pinned, lines: availableLines } = profileItems(
    [{ type: "Achievement", achievementId: 1 }],
    lines,
    [],
  )

  assert.equal(pinned[0].name, "Unavailable item")
  assert.equal(pinned[0].detail, "Achievement")
  assert.deepEqual(availableLines, lines)
})
