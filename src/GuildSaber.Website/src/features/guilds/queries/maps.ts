import { queryOptions, type QueryClient } from "@tanstack/react-query"
import { isDefined } from "remeda"
import type { GuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import {
  getRankedMapsWithScoresAtMe,
  type ContextId,
  type PlayerId,
} from "@/client"
import {
  getRankedMapsOptions,
  getRankedMapsWithScoresAtMeQueryKey,
} from "@/client/@tanstack/react-query.gen"
import { requireScoreOwner } from "@/features/guilds/utils/guildMapScores"
import { MAP_SCORE_STATUS } from "@/features/maps/utils/constants"

export interface GuildMapParams extends GuildMapFilters {
  pageSize: number
}

const mapRequest = (
  contextId: ContextId | undefined,
  filters: GuildMapParams,
) => ({
  path: { contextId: contextId ?? 0 },
  query: {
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
  },
})

export function guildMapsOptions(
  contextId: ContextId | undefined,
  filters: GuildMapParams,
) {
  return queryOptions({
    ...getRankedMapsOptions(mapRequest(contextId, filters)),
    enabled: isDefined(contextId),
    placeholderData: (data, previous) =>
      previous?.queryKey[0].path.contextId === contextId ? data : undefined,
    select: (page) => ({
      ...page,
      data: page.data?.map((rankedMap) => ({ rankedMap, rankedScores: [] })),
    }),
  })
}

interface ScoreViewer {
  playerId?: PlayerId
  editedAt?: string
  onSessionMismatch: (client: QueryClient, playerId?: PlayerId) => void
  onVerified: () => void
}

export function guildMapsWithScoresOptions(
  contextId: ContextId | undefined,
  filters: GuildMapParams,
  { playerId, editedAt, onSessionMismatch, onVerified }: ScoreViewer,
) {
  const { path, query } = mapRequest(contextId, filters)
  const { rankedScoreTypes, includeMapsWithoutScore } =
    MAP_SCORE_STATUS[filters.scoreStatus]
  const request = {
    path,
    query: { ...query, rankedScoreTypes, includeMapsWithoutScore },
  }

  return queryOptions({
    queryKey: [
      ...getRankedMapsWithScoresAtMeQueryKey(request),
      playerId,
      editedAt,
    ] as const,
    enabled: isDefined(contextId) && isDefined(playerId),
    queryFn: async ({ client, signal }) => {
      const result = await getRankedMapsWithScoresAtMe({
        ...request,
        signal,
        cache: "no-store",
        retry: 0,
      })
      signal.throwIfAborted()

      const page = requireScoreOwner(result, playerId, () =>
        onSessionMismatch(client, playerId),
      )
      onVerified()

      return page
    },
    placeholderData: (data, previous) => {
      if (!previous) {
        return
      }

      const [lastRequest, viewer, lastEdit] = previous.queryKey

      if (
        lastRequest.path.contextId === contextId &&
        viewer === playerId &&
        lastEdit === editedAt &&
        lastRequest.query?.rankedScoreTypes === rankedScoreTypes
      ) {
        return data
      }
    },
  })
}
