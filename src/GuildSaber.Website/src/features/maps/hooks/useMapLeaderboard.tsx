import { useQuery } from "@tanstack/react-query"
import type { GuildExtended } from "@/client"
import { getContextPointRankedMapLeaderboardOptions } from "@/client/@tanstack/react-query.gen"
import { useMapContext } from "@/features/maps/contexts/mapContext"
import { useMapLeaderboardFilters } from "@/features/maps/hooks/useMapLeaderboardFilters"
import { leaderboardPoints } from "@/features/maps/utils/leaderboardPoints"

export const useMapLeaderboard = (guild?: GuildExtended) => {
  const map = useMapContext()
  const [{ point, page, sortBy, order, search }] = useMapLeaderboardFilters()
  const { contextPoints, activePoint } = leaderboardPoints(
    guild,
    map?.contextId,
    point,
  )

  const path = {
    contextId: String(map?.contextId ?? ""),
    pointId: String(activePoint?.id ?? ""),
    rankedMapId: map?.id ?? "",
  }

  const {
    data: leaderboard,
    isLoading,
    isFetching,
    isError,
  } = useQuery({
    ...getContextPointRankedMapLeaderboardOptions({
      path,
      query: { page, sortBy, order, search },
    }),
    enabled: Boolean(map && activePoint),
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

  return {
    contextPoints,
    activePoint,
    leaderboard,
    isLoading: !guild || !map || isLoading,
    isFetching,
    isError,
  }
}
