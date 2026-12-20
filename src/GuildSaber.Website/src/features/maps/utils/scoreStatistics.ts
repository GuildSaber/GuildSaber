import type { AccuracyTracker, ScoreGraphTracker } from "@/client"

export type Hand = "left" | "right"

export interface AccuracySample {
  time: number
  accuracy: number
}

const cutParts = [
  { name: "Before-cut", max: 70 },
  { name: "Accuracy", max: 15 },
  { name: "After-cut", max: 30 },
]

export const statNumber = (value: unknown) => {
  if (typeof value === "number") {
    return value
  }

  return typeof value === "string" && value.trim() ? Number(value) : Number.NaN
}

export const handStatistics = (tracker: AccuracyTracker, hand: Hand) => {
  const cut = tracker[`${hand}AverageCutGraphGrid`]

  if (!Array.isArray(cut) || cut.length !== cutParts.length) {
    return
  }

  const grid = cutParts.map((part, index) => ({
    ...part,
    value: statNumber(cut[index]),
  }))
  const value = statNumber(hand === "left" ? tracker.accLeft : tracker.accRight)
  const timeDependence = statNumber(tracker[`${hand}TimeDependence`])
  const preSwing = statNumber(tracker[`${hand}PreSwing`])
  const postSwing = statNumber(tracker[`${hand}PostSwing`])

  if (
    !grid.every((part) => part.value >= 0 && part.value <= part.max) ||
    ![value, timeDependence, preSwing, postSwing].every(Number.isFinite)
  ) {
    return
  }

  return { grid, value, timeDependence, preSwing, postSwing }
}

export const accuracyGraph = (
  graph: ScoreGraphTracker["graph"],
  durationSeconds: number,
) => {
  if (
    !Array.isArray(graph) ||
    graph.length < 2 ||
    !Number.isFinite(durationSeconds) ||
    durationSeconds <= 0
  ) {
    return
  }

  const points: AccuracySample[] = []
  let min = 100

  for (const [index, sample] of graph.entries()) {
    const accuracy = statNumber(sample) * 100

    if (!Number.isFinite(accuracy) || accuracy < 0 || accuracy > 100) {
      return
    }

    min = Math.min(min, accuracy)
    points.push({
      time: (index / (graph.length - 1)) * durationSeconds,
      accuracy,
    })
  }

  return { points, lowerBound: Math.max(0, Math.floor(min) - 1) }
}
