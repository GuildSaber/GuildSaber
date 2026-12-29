import assert from "node:assert/strict"
import { test } from "node:test"
import {
  checkpointProgress,
  describeTile,
} from "../src/features/players/utils/checkpointProgress.ts"

const xp = (currentXp: number) => ({
  requirement: {
    type: "XpThreshold" as const,
    currentXp,
    requiredXp: 1200,
    requiredXpCategoryId: 9,
  },
  unsatisfiedPrerequisiteGroups: [],
})

const line = { id: 3, name: "Main", current: null, next: null }
const first = {
  ...xp(0),
  type: "Visible" as const,
  achievement: { id: 4, info: { name: "Level 1", color: 0 } },
  isEarned: false,
}

test("the first checkpoint is a goal until the player earns it", () => {
  const tile = describeTile({ line: { ...line, next: first } })

  assert.equal(tile.title, "Level 1")
  assert.equal(tile.subtitle, "Next Main")
  assert.equal(tile.current, null)
  assert.equal(tile.xpStart, 0)
})

test("a visible goal never replaces a hidden current checkpoint", () => {
  const tile = describeTile({
    line: { ...line, current: { type: "Hidden" }, next: first },
  })

  assert.equal(tile.title, "Secret achievement")
  assert.equal(tile.achievement, undefined)
  assert.equal(tile.next, first)
  assert.equal(tile.hasDetails, true)
})

test("empty lines and hidden-only lines have no details to open", () => {
  assert.equal(describeTile({ line }).hasDetails, false)
  const hidden = describeTile({ line: { ...line, next: { type: "Hidden" } } })

  assert.equal(hidden.hasDetails, false)
  assert.equal(hidden.achievement, undefined)
})

test("XP is measured from the previous threshold, with absolute totals in the label", () => {
  assert.deepEqual(checkpointProgress(xp(1050), 1000), {
    percent: 25,
    label: "1,050 / 1,200 XP",
  })
  assert.equal(checkpointProgress(xp(1050)).percent, 87.5)
})

test("XP stays in range after a recalculation or while prerequisites are pending", () => {
  assert.equal(checkpointProgress(xp(950), 1000).percent, 0)
  assert.equal(checkpointProgress(xp(1500), 1000).percent, 100)
})

test("pass progress uses the required count and preserves extra passes", () => {
  const progress = checkpointProgress({
    requirement: {
      type: "Pass",
      passCount: "12",
      requiredPassCount: "10",
      totalMapCount: "40",
    },
    unsatisfiedPrerequisiteGroups: [],
  })

  assert.deepEqual(progress, { percent: 100, label: "12 / 10 passes" })
})

test("milestones report missing groups without guessing how many were satisfied", () => {
  const progress = checkpointProgress({
    requirement: { type: "Milestone" },
    unsatisfiedPrerequisiteGroups: [
      { earnedCount: 1, requiredCount: 2, achievements: [{ type: "Hidden" }] },
    ],
  })

  assert.deepEqual(progress, { percent: undefined, label: "1 group remaining" })
})
