import { queryOptions } from "@tanstack/react-query"
import { getRankedMap, type PlayerExtended, type RankedMap } from "@/client"
import {
  getMemberAchievementsProgressOptions,
  getRankedMapQueryKey,
} from "@/client/@tanstack/react-query.gen"
import { isJoined } from "@/features/guilds/utils/membership"
import { requireApiData } from "@/lib/apiError"

type Viewer = PlayerExtended | null | undefined

export const rankedMapOptions = (mapId: string, viewer: Viewer) => {
  const path = { rankedMapId: mapId }
  // The map's guild is unknown until the first response. Hidden achievements depend on the viewer.
  const memberships = viewer?.members.map(({ guildId, editedAt }) => [
    guildId,
    editedAt,
  ])

  return queryOptions({
    queryKey: [
      ...getRankedMapQueryKey({ path }),
      viewer?.player.id,
      memberships,
    ],
    queryFn: async ({ signal }) =>
      requireApiData(await getRankedMap({ path, signal })),
    gcTime: 0,
  })
}

export const mapAchievementProgressOptions = (
  map: RankedMap,
  viewer: Viewer,
) => {
  const membership = viewer?.members.find(
    (member) => member.guildId === map.guildId,
  )

  return queryOptions({
    ...getMemberAchievementsProgressOptions({
      path: {
        contextId: String(map.contextId),
        playerId: String(viewer?.player.id),
      },
    }),
    enabled: map.achievements.length > 0 && isJoined(membership),
    gcTime: 0,
  })
}
