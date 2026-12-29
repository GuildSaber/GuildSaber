import { isDefined } from "remeda"
import type { RankedMapSimple, RankedScore } from "@/client"

export const RankedScoreType = {
  Valid: "Valid",
  Pending: "Pending",
  Accepted: "Accepted",
  Refused: "Refused",
  Invalid: "Invalid",
} as const satisfies { [Type in RankedScore["type"]]: Type }

const scoreNumber = (value: number | string | undefined) => {
  if (!isDefined(value) || (typeof value === "string" && !value.trim())) {
    return undefined
  }

  const parsed = Number(value)

  return Number.isFinite(parsed) && parsed >= 0 ? parsed : undefined
}

export const formatScore = (score: number | string) =>
  scoreNumber(score)?.toLocaleString() ?? "–"

export const formatPoints = (points: number | string) =>
  scoreNumber(points)?.toFixed(2) ?? "–"

export const scoreVersion = (
  rankedMap: RankedMapSimple,
  rankedScore: RankedScore,
) =>
  rankedMap.versions.find(
    ({ difficulty }) =>
      String(difficulty.id) === String(rankedScore.score.songDifficultyId),
  )

export const getAccuracy = (
  rankedMap: RankedMapSimple,
  rankedScore: RankedScore,
) => {
  const version = scoreVersion(rankedMap, rankedScore)
  const maxScore = scoreNumber(version?.difficulty.stats.maxScore)
  const raw = scoreNumber(rankedScore.score.baseScore)

  if (!maxScore || !isDefined(raw) || raw > maxScore) {
    return undefined
  }

  return (raw / maxScore) * 100
}

export const formatAccuracy = (
  rankedMap: RankedMapSimple,
  rankedScore: RankedScore,
) => {
  const accuracy = getAccuracy(rankedMap, rankedScore)

  return !isDefined(accuracy) ? "–" : `${accuracy.toFixed(2)}%`
}

// Pending and refused scores also carry raw points, but those points have not been awarded.
export const awardedPoints = (score: RankedScore) =>
  score.type === RankedScoreType.Valid ||
  score.type === RankedScoreType.Accepted
    ? score.rawPoints
    : undefined
