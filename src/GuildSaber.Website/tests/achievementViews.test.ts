import assert from "node:assert/strict"
import { test } from "node:test"
import { achievementViews } from "../src/features/achievement-editor/graph/achievementViews.ts"

const achievement = (id: number, ...sources: number[]) => ({
  id,
  name: "Lvl 1",
  prerequisiteGroups: sources.length
    ? [{ requiredCount: 1, achievementIds: sources }]
    : [],
})

test("line membership and prerequisite links describe different sets of achievements", () => {
  const nodes = [
    achievement(1),
    achievement(2),
    achievement(3, 1, 4),
    achievement(4),
    achievement(5),
  ]
  const { standalone, prerequisites, viewFor } = achievementViews(nodes, [
    { id: 1, name: "Main", achievementIds: [1, 2] },
    { id: 2, name: "Secondary", achievementIds: [2] },
  ])

  assert.deepEqual(
    standalone.map(({ id }) => id),
    [3, 4, 5],
  )
  assert.deepEqual(
    prerequisites.map(({ id }) => id),
    [1, 3, 4],
  )
  assert.equal(viewFor(1, "standalone"), "lines")
  assert.equal(viewFor(2, "prerequisites"), "lines")
  assert.equal(viewFor(3, "lines"), "standalone")
  assert.equal(viewFor(4, "prerequisites"), "prerequisites")
  assert.equal(viewFor(5, "prerequisites"), "standalone")
})

test("previewing a line moves checkpoints out of standalone without changing the saved order or visibility", () => {
  const nodes = [
    { ...achievement(1), excludeFromRankedMaps: true },
    { ...achievement(2), hidden: true },
  ]
  const saved = achievementViews(nodes, [])
  const preview = achievementViews(nodes, [
    { id: "draft", name: "Prestige", achievementIds: [2, 1] },
  ])

  assert.deepEqual(saved.standalone, nodes)
  assert.deepEqual(preview.standalone, [])
  assert.deepEqual(preview.prerequisites, [])
  assert.equal(preview.byId.get(1)?.excludeFromRankedMaps, true)
  assert.equal(preview.byId.get(2)?.hidden, true)
})

test("an empty line and a missing prerequisite cannot create a phantom connection", () => {
  const nodes = [achievement(1, 99)]
  const views = achievementViews(nodes, [
    { id: 1, name: "Empty", achievementIds: [] },
  ])

  assert.deepEqual(views.standalone, nodes)
  assert.deepEqual(views.prerequisites, [])
})

test("leaving a line preview uses the saved membership of added and removed checkpoints", () => {
  const saved = [{ id: 1, name: "Main", achievementIds: [1] }]
  const preview = achievementViews(
    [achievement(1), achievement(2)],
    [{ ...saved[0], achievementIds: [2] }],
  )

  assert.equal(preview.viewFor(1, "lines", saved), "lines")
  assert.equal(preview.viewFor(2, "lines", saved), "standalone")
})
