import type { RankedMapSimple, RankedScore } from "@/client"

const scoreNumber = (value: number | string | undefined) => {
  if (value === undefined || (typeof value === "string" && !value.trim())) {
    return undefined
  }

  const parsed = Number(value)

  return Number.isFinite(parsed) && parsed >= 0 ? parsed : undefined
}

export const formatScore = (score: number | string) =>
  scoreNumber(score)?.toLocaleString() ?? "–"

export const formatPoints = (points: number | string) =>
  scoreNumber(points)?.toFixed(2) ?? "–"

export const getAccuracy = (
  rankedMap: RankedMapSimple,
  rankedScore: RankedScore,
) => {
  const { baseScore, songDifficultyId } = rankedScore.score
  const version = rankedMap.versions.find(
    (v) => String(v.difficulty.id) === String(songDifficultyId),
  )
  const maxScore = scoreNumber(version?.difficulty.stats.maxScore)
  const raw = scoreNumber(baseScore)

  if (!maxScore || raw === undefined || raw > maxScore) {
    return undefined
  }

  return (raw / maxScore) * 100
}

export const formatAccuracy = (
  rankedMap: RankedMapSimple,
  rankedScore: RankedScore,
) => {
  const accuracy = getAccuracy(rankedMap, rankedScore)

  return accuracy === undefined ? "–" : `${accuracy.toFixed(2)}%`
}

// Pending and refused scores also carry raw points, but those points have not been awarded.
export const awardedPoints = (score: RankedScore) =>
  score.type === "Valid" || score.type === "Accepted"
    ? score.rawPoints
    : undefined
