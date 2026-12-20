import assert from "node:assert/strict"
import { test } from "node:test"
import type { Requirement } from "@/client"
import {
  achievementDraft,
  buildAchievementRequest,
  changeRequirement,
} from "../src/features/achievement-editor/utils/achievementDraft.ts"

const pass = { requiredPassCount: 0, perPassXp: 0, categoryFilter: null }

const requirements: Requirement[] = [
  { type: "Milestone" },
  { type: "XpThreshold", requiredXp: 0, requiredXpCategoryId: 2 },
  { type: "RankedMapList", ...pass },
  { type: "AccStar", minStar: 0, maxStar: null, ...pass },
  {
    type: "DiffStar",
    minStar: 4.5,
    maxStar: 5,
    ...pass,
    categoryFilter: { type: "AnySelected", categoryIds: [2, 3] },
  },
]

for (const requirement of requirements) {
  test(`editing another field preserves a saved ${requirement.type} configuration`, () => {
    const saved = {
      info: { name: " Lvl 5 ", color: -16548225 },
      requirement,
      hideUntilEarned: false,
      excludeFromRankedMaps: true,
      discordBindings: { roleId: "18446744073709551615" },
      completionReward: { amount: 0, categoryId: 2 },
      prerequisiteGroups: [{ requiredCount: 2, achievementIds: [6, 7] }],
    }
    const draft = achievementDraft({
      ...saved,
      id: 5,
      contextId: 1,
      prerequisiteGroups: saved.prerequisiteGroups.map((group) => ({
        ...group,
        id: 9,
      })),
    })
    draft.hidden = true

    assert.deepEqual(buildAchievementRequest(draft, saved.info.name), {
      body: { ...saved, hideUntilEarned: true },
    })
  })
}

test("ranked map visibility defaults to included and can change independently of hiding until earned", () => {
  const draft = achievementDraft()
  draft.name = "Precision"
  draft.requirement.type = "RankedMapList"

  assert.equal(draft.excludeFromRankedMaps, false)
  draft.excludeFromRankedMaps = true
  const excluded = buildAchievementRequest(draft)
  assert.ok("body" in excluded)
  assert.equal(excluded.body.excludeFromRankedMaps, true)
  assert.equal(excluded.body.hideUntilEarned, false)

  draft.excludeFromRankedMaps = false
  const included = buildAchievementRequest(draft)
  assert.deepEqual(included, {
    body: { ...excluded.body, excludeFromRankedMaps: false },
  })
})

test("incomplete XP cannot clear a reward and decimal entry accepts either separator", () => {
  const draft = achievementDraft()
  draft.name = "Precision"
  draft.requirement.type = "RankedMapList"

  for (const invalid of ["1e", "0x10", "1.2.3", "-1", "1e40"]) {
    draft.requirement.perPassXp = invalid
    const result = buildAchievementRequest(draft)
    assert.ok("error" in result)
    assert.equal(result.section, "details")
  }

  for (const [input, expected] of [
    ["", null],
    ["0", 0],
    ["1,5", 1.5],
    ["1.5", 1.5],
  ] as const) {
    draft.requirement.perPassXp = input
    const result = buildAchievementRequest(draft)
    assert.ok(
      "body" in result && result.body.requirement.type === "RankedMapList",
    )
    assert.equal(result.body.requirement.perPassXp, expected)
  }
})

test("an exclusion follows pass requirements but clears when a draft stops using maps", () => {
  const draft = achievementDraft()
  draft.requirement.type = "RankedMapList"
  draft.excludeFromRankedMaps = true

  for (const requirement of requirements) {
    const next = changeRequirement(draft, {
      ...draft.requirement,
      type: requirement.type,
    })
    assert.equal(next.excludeFromRankedMaps, "requiredPassCount" in requirement)
  }
})

test("editing a saved XP threshold preserves an explicit map exclusion", () => {
  const draft = achievementDraft()
  draft.requirement.type = "XpThreshold"
  draft.excludeFromRankedMaps = true
  const next = changeRequirement(draft, {
    ...draft.requirement,
    requiredXp: "123",
  })
  assert.equal(next.excludeFromRankedMaps, true)
})
