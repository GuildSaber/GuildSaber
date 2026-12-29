import { first } from "remeda"
import type {
  GuildExtended,
  RankedMap,
  RankedScoreWithRankedMap,
} from "@/client"

type GuildPoints = Pick<GuildExtended, "contexts" | "pointsLite">

const pointsForContext = (
  guild: GuildPoints | undefined,
  contextId: RankedMap["contextId"] | undefined,
) => {
  const context = guild?.contexts.find(
    (candidate) => candidate.id === Number(contextId),
  )
  const pointIds = new Set(context?.pointIds?.map(Number))

  return (
    guild?.pointsLite.filter((point) => pointIds.has(Number(point.id))) ?? []
  )
}

// A score always belongs to a specific point, even if the guild has since removed it.
export const scorePoint = (
  guild: GuildPoints,
  { rankedMap, rankedScore }: RankedScoreWithRankedMap,
) =>
  pointsForContext(guild, rankedMap.contextId).find(
    (point) => String(point.id) === String(rankedScore.pointId),
  )

export const leaderboardPoints = (
  guild: GuildPoints | undefined,
  contextId: RankedMap["contextId"] | undefined,
  requestedPoint: string,
) => {
  const contextPoints = pointsForContext(guild, contextId)
  const activePoint =
    contextPoints.find((point) => String(point.id) === requestedPoint) ??
    first(contextPoints)

  return { contextPoints, activePoint }
}
