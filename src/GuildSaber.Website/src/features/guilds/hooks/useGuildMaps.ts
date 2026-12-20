import { useQuery } from "@tanstack/react-query"
import { useRef } from "react"
import type { GuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { getRankedMapsWithScoresAtMe } from "@/client"
import {
  getPlayerExtendedAtMeQueryKey,
  getRankedMapsOptions,
  getRankedMapsWithScoresAtMeQueryKey,
} from "@/client/@tanstack/react-query.gen"
import { useSession } from "@/features/auth/hooks/useSession"
import { resetStaleSession } from "@/features/auth/utils/sessionCache"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import {
  requireScoreOwner,
  selectGuildMapScore,
} from "@/features/guilds/utils/guildMapScores"
import { MAP_SCORE_STATUS } from "@/features/maps/utils/constants"
import { leaderboardPoints } from "@/features/maps/utils/leaderboardPoints"

interface Params extends GuildMapFilters {
  pageSize: number
}

export const useGuildMaps = (filters: Params) => {
  const sessionQuery = useSession()
  const { data: session } = sessionQuery
  const { guildId, guild, context, defaultId } = useGuildRoute()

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
    enabled: Boolean(context) && session === null,
    placeholderData: (data, previous) =>
      previous?.queryKey[0].path?.contextId === path.contextId
        ? data
        : undefined,
    select: (page) => ({
      ...page,
      data: page.data?.map((rankedMap) => ({ rankedMap, rankedScores: [] })),
    }),
  })

  const playerId = session?.player.id
  const refreshedFor = useRef<typeof playerId>(undefined)
  const membership = session?.members.find(
    (member) => member.guildId === guildId,
  )

  const { rankedScoreTypes, includeMapsWithoutScore } =
    MAP_SCORE_STATUS[filters.scoreStatus]
  const scoreParams = {
    path,
    query: { ...query, rankedScoreTypes, includeMapsWithoutScore },
  }

  const mapsWithScores = useQuery({
    queryKey: [
      ...getRankedMapsWithScoresAtMeQueryKey(scoreParams),
      playerId,
      membership?.editedAt,
    ] as const,
    queryFn: async ({ client, signal }) => {
      const result = await getRankedMapsWithScoresAtMe({
        ...scoreParams,
        signal,
        cache: "no-store",
        retry: 0,
      })
      signal.throwIfAborted()

      const page = requireScoreOwner(result, playerId, () => {
        // A session refresh can return the same player while the scores endpoint still rejects them.
        if (refreshedFor.current !== playerId) {
          refreshedFor.current = playerId
          void resetStaleSession(
            client,
            getPlayerExtendedAtMeQueryKey(),
            playerId,
          )
        }
      })

      refreshedFor.current = undefined

      return page
    },
    enabled: Boolean(context) && Boolean(session),
    // Keep the previous page only within the same context, membership and score filter.
    placeholderData: (data, previous) => {
      if (!previous) {
        return
      }

      const [request, viewer, editedAt] = previous.queryKey

      if (
        request.path.contextId === path.contextId &&
        viewer === playerId &&
        editedAt === membership?.editedAt &&
        request.query?.rankedScoreTypes === rankedScoreTypes
      ) {
        return data
      }
    },
  })

  const result = session ? mapsWithScores : maps
  const page = result.data
  const sessionFailed = session === undefined && sessionQuery.isError

  return {
    scores: page?.data?.map(({ rankedMap, rankedScores }) => {
      const { contextPoints } = leaderboardPoints(
        guild,
        rankedMap.contextId,
        "",
      )
      const selected = selectGuildMapScore(
        rankedScores,
        contextPoints,
        filters.scoreStatus,
      )

      return {
        rankedMap,
        defaultId,
        rankedScore: selected?.rankedScore,
        point: contextPoints.length > 1 ? selected?.point : undefined,
      }
    }),
    totalCount: page?.totalCount,
    totalPages: Number(page?.totalPages ?? 1),
    isLoading: !context || sessionQuery.isPending || result.isLoading,
    isFetching: result.isFetching,
    isError: sessionFailed || result.isError,
    retry: () => {
      refreshedFor.current = undefined

      if (sessionFailed) {
        void sessionQuery.refetch()
      } else {
        void result.refetch()
      }
    },
  }
}
