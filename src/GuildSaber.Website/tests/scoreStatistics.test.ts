import assert from "node:assert/strict"
import { test } from "node:test"
import {
  accuracyGraph,
  handStatistics,
} from "../src/features/maps/utils/scoreStatistics.ts"

const tracker = {
  accLeft: 91,
  accRight: "94",
  leftPreSwing: 0.8,
  rightPreSwing: "0.9",
  leftPostSwing: 0.7,
  rightPostSwing: "0.8",
  leftTimeDependence: 0.1,
  rightTimeDependence: "0.2",
  leftAverageCutGraphGrid: [55, 11, 25],
  rightAverageCutGraphGrid: ["56", 12, "26"],
  accuracyGrid: [],
}

test("a missing or invalid cut grid leaves the other hand available", () => {
  for (const cut of [
    [],
    [55, 11],
    [55, 11, 25, 0],
    [55, "", 25],
    [55, "NaN", 25],
    [55, 11, Infinity],
  ]) {
    const stats = { ...tracker, leftAverageCutGraphGrid: cut }

    assert.equal(handStatistics(stats, "left"), undefined)
    assert.deepEqual(
      handStatistics(stats, "right")?.grid.map((part) => part.value),
      [56, 12, 26],
    )
  }
})

test("hand statistics preserve zero cuts and reject invalid measurements", () => {
  const zero = { ...tracker, accLeft: 0, leftAverageCutGraphGrid: [0, 0, 0] }

  assert.equal(handStatistics(zero, "left")?.value, 0)
  assert.equal(
    handStatistics(
      { ...tracker, leftAverageCutGraphGrid: [70, 16, 30] },
      "left",
    ),
    undefined,
  )
  assert.equal(
    handStatistics({ ...tracker, rightTimeDependence: "NaN" }, "right"),
    undefined,
  )
  assert.equal(handStatistics({ ...tracker, accRight: "" }, "right"), undefined)
})

test("the accuracy chart uses the recorded first sample and the full play duration", () => {
  assert.deepEqual(accuracyGraph(["0.85", 0.9, 0.95], 61.2)?.points, [
    { time: 0, accuracy: 85 },
    { time: 30.6, accuracy: 90 },
    { time: 61.2, accuracy: 95 },
  ])
  assert.equal(accuracyGraph([0, 1], 30)?.lowerBound, 0)
  assert.equal(accuracyGraph([1, 1], 30)?.lowerBound, 99)
})

test("an incomplete accuracy chart never invents measurements or a time axis", () => {
  for (const graph of [[], [1], [0.8, "NaN"], [0.8, ""], [-1, 1], [0.5, 1.5]]) {
    assert.equal(accuracyGraph(graph, 30), undefined)
  }

  for (const duration of [0, -1, Infinity, Number.NaN]) {
    assert.equal(accuracyGraph([0.8, 0.9], duration), undefined)
  }
})
