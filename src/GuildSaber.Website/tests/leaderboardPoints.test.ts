import assert from "node:assert/strict"
import { test } from "node:test"
import { leaderboardPoints } from "../src/features/maps/utils/leaderboardPoints.ts"

const guild = {
  contexts: [
    { id: 1, pointIds: [10] },
    { id: 2, pointIds: [20, "21"] },
    { id: 3, pointIds: [] },
  ],
  pointsLite: [
    { id: 10, name: "Default" },
    { id: "20", name: "Tournament" },
    { id: 21, name: "Accuracy" },
  ],
}

test("a point from another context falls back to the map's first point", () => {
  const { contextPoints, activePoint } = leaderboardPoints(guild, "2", "10")

  assert.deepEqual(contextPoints, guild.pointsLite.slice(1))
  assert.equal(activePoint, guild.pointsLite[1])
})

test("a deep link can select another point within the map's context", () => {
  assert.equal(
    leaderboardPoints(guild, 2, "21").activePoint,
    guild.pointsLite[2],
  )
})

test("an empty or missing context never borrows points from the default context", () => {
  for (const id of [3, 4]) {
    const { contextPoints, activePoint } = leaderboardPoints(guild, id, "10")

    assert.deepEqual(contextPoints, [])
    assert.equal(activePoint, undefined)
  }
})
