import { isDefined } from "remeda"
import type {
  GetRankedMapsWithScoresAtMeResponse,
  PlayerId,
  PointLite,
  RankedScore,
} from "@/client"
import type { GuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { RankedScoreType } from "@/features/maps/utils/score"

type ScoreStatus = GuildMapFilters["scoreStatus"]

const scoreStatus: Record<RankedScore["type"], Exclude<ScoreStatus, "All">> = {
  [RankedScoreType.Valid]: "Passed",
  [RankedScoreType.Accepted]: "Passed",
  [RankedScoreType.Pending]: "Pending",
  [RankedScoreType.Refused]: "Unpassed",
  [RankedScoreType.Invalid]: "Unpassed",
}

// The API filters maps, but returns the selected play for every point on each matching map.
export const selectGuildMapScore = (
  scores: RankedScore[],
  points: PointLite[],
  filter: ScoreStatus,
) => {
  for (const point of points) {
    const rankedScore = scores.find(
      (score) =>
        score.isSelected &&
        String(score.pointId) === String(point.id) &&
        (filter === "All" || scoreStatus[score.type] === filter),
    )

    if (rankedScore) {
      return { rankedScore, point }
    }
  }
}

export const requireScoreOwner = (
  result: { data?: GetRankedMapsWithScoresAtMeResponse; response?: Response },
  playerId: PlayerId | undefined,
  refreshSession: () => void,
) => {
  const mismatch = result.data?.data?.some((map) =>
    map.rankedScores.some((score) => score.playerId !== playerId),
  )

  if (mismatch || result.response?.status === 401) {
    refreshSession()
    throw new Error("Your GuildSaber session changed.")
  }

  if (!result.data || !isDefined(playerId)) {
    throw new Error("Could not load your ranked scores.")
  }

  return result.data
}
