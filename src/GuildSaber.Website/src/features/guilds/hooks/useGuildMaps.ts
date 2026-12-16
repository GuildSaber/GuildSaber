import { getRankedMapsWithScoresAtMe } from "@/client"
import { getRankedMapsOptions, getRankedMapsWithScoresAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { useSession } from "@/features/auth/hooks/useSession"
import type { GuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { MAP_SCORE_STATUS } from "@/utils/constants"
import { useQuery } from "@tanstack/react-query"

interface Params extends GuildMapFilters {
  pageSize: number
}

export const useGuildMaps = (filters: Params) => {
  const { data: session } = useSession()
  const { guildId, context } = useGuildRoute()

  const path = { contextId: context?.id ?? 0 }
  const query = {
    search: filters.search,
    order: filters.order,
    sortBy: filters.sort,
    difficultyStarFrom: filters.stars[0],
    difficultyStarTo: filters.stars[1],
    bpmFrom: filters.bpm[0],
    bpmTo: filters.bpm[1],
    page: filters.page,
    pageSize: filters.pageSize,
    categoryIds: filters.categories,
    matchAnyCategory: filters.matchAnyCategory,
  }

  const maps = useQuery({
    ...getRankedMapsOptions({ path, query }),
    enabled: Boolean(context) && !session,
    placeholderData: (data, previous) => (previous?.queryKey[0].path?.contextId === path.contextId ? data : undefined),
    select: (page) => ({
      ...page,
      data: page.data?.map((rankedMap) => ({ rankedMap, rankedScores: [] })),
    }),
  })

  const playerId = session?.player.id
  const membership = session?.members.find((member) => member.guildId === guildId)

  const { rankedScoreTypes, includeMapsWithoutScore } = MAP_SCORE_STATUS[filters.scoreStatus]
  const scoreParams = { path, query: { ...query, rankedScoreTypes, includeMapsWithoutScore } }

  const mapsWithScores = useQuery({
    queryKey: [...getRankedMapsWithScoresAtMeQueryKey(scoreParams), playerId, membership?.editedAt] as const,
    queryFn: async ({ signal }) => {
      const { data } = await getRankedMapsWithScoresAtMe({ ...scoreParams, signal, throwOnError: true })

      return data
    },
    enabled: Boolean(context) && Boolean(session),
    // Keep the previous page while filtering within the same context and membership.
    placeholderData: (data, previous) => {
      if (!previous) {
        return
      }

      const [request, viewer, editedAt] = previous.queryKey

      if (request.path?.contextId === path.contextId && viewer === playerId && editedAt === membership?.editedAt) {
        return data
      }
    },
  })

  const { data: page, isLoading, isFetching } = session ? mapsWithScores : maps

  return {
    scores: page?.data,
    totalCount: page?.totalCount,
    totalPages: Number(page?.totalPages ?? 1),
    isLoading: !context || isLoading,
    isFetching,
  }
}
