import type { GuildExtended, RankedMap } from "@/client"

export const validateMapSearch = (
  search: Record<string, unknown>,
): { point?: string } =>
  typeof search.point === "string" ? { point: search.point } : {}

export const leaderboardPoints = (
  guild: Pick<GuildExtended, "contexts" | "pointsLite"> | undefined,
  contextId: RankedMap["contextId"] | undefined,
  requestedPoint: string,
) => {
  const context = guild?.contexts.find(
    (candidate) => candidate.id === Number(contextId),
  )
  const pointIds = new Set(context?.pointIds?.map(Number))
  const contextPoints =
    guild?.pointsLite.filter((point) => pointIds.has(Number(point.id))) ?? []
  const activePoint =
    contextPoints.find((point) => String(point.id) === requestedPoint) ??
    contextPoints[0]

  return { contextPoints, activePoint }
}
