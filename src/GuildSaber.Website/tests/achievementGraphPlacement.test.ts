import assert from "node:assert/strict"
import { test } from "node:test"
import { arrangeAchievementGraph } from "../src/features/achievement-editor/graph/graphPlacement.ts"

const achievement = (id: number, ...sources: number[]) => ({
  id,
  name: String(id),
  prerequisiteGroups: sources.length
    ? [{ requiredCount: sources.length, achievementIds: sources }]
    : [],
})

const line = (id: number, ...achievementIds: number[]) => ({
  id,
  name: String(id),
  achievementIds,
})

const rankOf = (ranks: ReadonlyMap<number, number>, id: number) => {
  const rank = ranks.get(id)
  assert.ok(rank !== undefined, `Missing rank for achievement ${id}`)

  return rank
}

for (const authored of [true, false]) {
  test(`a join has room between parallel paths ${authored ? "with" : "without"} authored lines`, () => {
    const paths = [line(1, 1, 2, 3), line(2, 4, 5, 6), line(3, 7, 8, 9)]
    const nodes = [
      achievement(1),
      achievement(2, 1, 10),
      achievement(3, 2),
      achievement(4),
      achievement(5, 4),
      achievement(6, 5),
      achievement(7),
      achievement(8, 7),
      achievement(9, 8),
      achievement(10, 5, 8),
    ]
    const { ranks, tracks } = arrangeAchievementGraph(
      nodes,
      authored ? paths : [],
    )

    assert.equal(rankOf(ranks, 5), rankOf(ranks, 8))
    assert(
      rankOf(ranks, 5) < rankOf(ranks, 10) &&
        rankOf(ranks, 10) < rankOf(ranks, 2),
    )
    assert.equal(rankOf(ranks, 3), rankOf(ranks, 6))
    assert.equal(rankOf(ranks, 6), rankOf(ranks, 9))
    for (const path of paths) {
      assert(
        tracks.some((track) =>
          path.achievementIds.every((id) => track.includes(id)),
        ),
      )
    }
  })
}

test("a shared checkpoint appears once and a prerequisite cycle stays on one row", () => {
  const nodes = [
    achievement(1),
    achievement(2, 1, 3),
    achievement(3, 2),
    achievement(4, 3),
  ]
  const { ranks, tracks } = arrangeAchievementGraph(nodes, [
    line(1, 1, 2, 4),
    line(2, 4, 3, 2),
  ])

  assert.deepEqual(
    tracks.flat().sort((a, b) => a - b),
    [1, 2, 3, 4],
  )
  assert.equal(rankOf(ranks, 2), rankOf(ranks, 3))
  assert(
    rankOf(ranks, 1) < rankOf(ranks, 2) && rankOf(ranks, 3) < rankOf(ranks, 4),
  )
  for (const track of tracks) {
    assert.equal(new Set(track.map((id) => ranks.get(id))).size, track.length)
  }
})

test("distant junctions can share the interior gap between their prerequisite paths", () => {
  const paths = Array.from({ length: 6 }, (_, index) => {
    const start = 10 * index

    return line(index, start, start + 1, start + 2, start + 3)
  })
  const laterJoin = achievement(
    70,
    ...paths.slice(1).map((path) => path.achievementIds[2]),
  )
  const earlyJoin = achievement(
    71,
    ...paths.map((path) => path.achievementIds[0]),
  )
  const nodes = paths.flatMap(
    ({ achievementIds: [first, second, third, fourth] }, index) => [
      achievement(first),
      achievement(second, first),
      index === 0
        ? achievement(third, second, laterJoin.id)
        : achievement(third, second),
      achievement(fourth, third),
    ],
  )
  const unrelated = line(7, 80, 81)
  const layout = (joins: Array<ReturnType<typeof achievement>>) =>
    arrangeAchievementGraph(
      [...nodes, ...joins, achievement(80), achievement(81)],
      [...paths, unrelated],
    )
  const trackOf = (tracks: number[][], id: number) =>
    tracks.findIndex((ids) => ids.includes(id))

  for (const joins of [[laterJoin], [laterJoin, earlyJoin]]) {
    const { tracks } = layout(joins)
    const inputs = paths
      .slice(1)
      .map((path) => trackOf(tracks, path.achievementIds[2]))
    const gate = trackOf(tracks, laterJoin.id)
    assert(gate > Math.min(...inputs) && gate < Math.max(...inputs))

    if (joins.length > 1) {
      assert.equal(gate, trackOf(tracks, earlyJoin.id))
    }
  }
})
