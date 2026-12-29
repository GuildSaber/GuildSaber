import { queryOptions } from "@tanstack/react-query"
import type { PointLite, RankedMap } from "@/client"
import type { LeaderboardFilters } from "@/features/maps/hooks/useMapLeaderboardFilters"
import { getContextPointRankedMapLeaderboardOptions } from "@/client/@tanstack/react-query.gen"

export const mapLeaderboardOptions = (
  map: RankedMap,
  point: PointLite | undefined,
  { page, sortBy, order, search }: LeaderboardFilters,
) => {
  const path = {
    contextId: String(map.contextId),
    pointId: String(point?.id ?? ""),
    rankedMapId: map.id,
  }

  return queryOptions({
    ...getContextPointRankedMapLeaderboardOptions({
      path,
      query: { page, sortBy, order, search },
    }),
    enabled: Boolean(point),
    placeholderData: (scores, previous) => {
      const previousPath = previous?.queryKey[0].path

      if (
        previousPath?.contextId === path.contextId &&
        previousPath.rankedMapId === path.rankedMapId &&
        previousPath.pointId === path.pointId
      ) {
        return scores
      }
    },
  })
}
