import { hashKey, queryOptions } from "@tanstack/react-query"
import type { PlayerScoreFilters } from "@/features/players/hooks/usePlayerScoreFilters"
import {
  getMemberAchievementProgress,
  getPlayerRankedScoresWithRankedMap,
  type PlayerExtended,
} from "@/client"
import {
  getMemberAchievementProgressQueryKey,
  getMemberContextStatsOptions,
  getPlayerRankedScoresWithRankedMapQueryKey,
} from "@/client/@tanstack/react-query.gen"

export interface PlayerRanking {
  guildId: number
  contextId: number
  playerId: number
  viewer: PlayerExtended | null
}

// Both progress and the maps attached to scores contain viewer-specific achievements.
const visibility = ({ guildId, viewer }: PlayerRanking) => ({
  viewerId: viewer?.player.id,
  editedAt: viewer?.members.find((member) => member.guildId === guildId)
    ?.editedAt,
})

const memberPath = (playerId: number, contextId: number) => ({
  playerId: String(playerId),
  contextId: String(contextId),
})

export const playerStatsOptions = (playerId: number, contextId: number) =>
  getMemberContextStatsOptions({ path: memberPath(playerId, contextId) })

export const playerProgressKey = (playerId: number, contextId: number) =>
  getMemberAchievementProgressQueryKey({
    path: memberPath(playerId, contextId),
  })

export const playerProgressOptions = (ranking: PlayerRanking) => {
  const path = memberPath(ranking.playerId, ranking.contextId)

  return queryOptions({
    queryKey: [
      ...playerProgressKey(ranking.playerId, ranking.contextId),
      visibility(ranking),
    ],
    queryFn: async ({ signal }) => {
      const { data, response, error } = await getMemberAchievementProgress({
        path,
        signal,
        cache: "no-store",
      })

      if (response?.status === 404) {
        return null
      }

      if (!data) {
        throw new Error("Could not load achievement progress.", {
          cause: error,
        })
      }

      return data
    },
    gcTime: 60_000,
  })
}

export const playerScoresOptions = (
  ranking: PlayerRanking,
  {
    page,
    sort,
    order,
    status,
    categories,
    matchAnyCategory,
  }: PlayerScoreFilters,
) => {
  const path = { playerId: ranking.playerId, contextId: ranking.contextId }
  const query = {
    sortBy: sort,
    order,
    rankedScoreTypes: status,
    categoryIds: categories,
    matchAnyCategory: categories.length > 1 ? matchAnyCategory : undefined,
  }

  const listKey = [
    ...getPlayerRankedScoresWithRankedMapQueryKey({ path, query }),
    visibility(ranking),
  ]

  return queryOptions({
    queryKey: [...listKey, page],
    queryFn: async ({ signal }) => {
      const { data } = await getPlayerRankedScoresWithRankedMap({
        path,
        query: { ...query, page },
        signal,
        cache: "no-store",
        throwOnError: true,
      })

      return data
    },
    placeholderData: (data, previous) =>
      previous && hashKey(previous.queryKey.slice(0, -1)) === hashKey(listKey)
        ? data
        : undefined,
    gcTime: 60_000,
  })
}
