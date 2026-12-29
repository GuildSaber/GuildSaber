import { queryOptions } from "@tanstack/react-query"
import {
  getAchievementLines,
  getAchievements,
  getCurrentMemberAchievementProfile,
  type ContextId,
  type PlayerId,
} from "@/client"
import { getCurrentMemberAchievementProfileQueryKey } from "@/client/@tanstack/react-query.gen"
import {
  byName,
  colorHex,
} from "@/features/achievement-editor/utils/achievementDisplay"
import { achievementLineNames } from "@/features/achievement-editor/utils/achievementLineNames"

export const profileEditorKey = (playerId: PlayerId, contextId: ContextId) =>
  [
    ...getCurrentMemberAchievementProfileQueryKey({
      path: { contextId: String(contextId) },
    }),
    playerId,
  ] as const

export const profileEditorOptions = (
  playerId: PlayerId,
  contextId: ContextId,
) =>
  queryOptions({
    queryKey: [...profileEditorKey(playerId, contextId), "editor"],
    gcTime: 0,
    queryFn: async ({ signal }) => {
      const options = {
        path: { contextId: String(contextId) },
        signal,
        cache: "no-store",
        throwOnError: true,
      } as const

      const [selection, catalog, achievements] = await Promise.all([
        getCurrentMemberAchievementProfile(options),
        getAchievementLines({
          ...options,
          query: { includeCheckpoints: true },
        }),
        getAchievements(options),
      ])

      const { lines, mainLineId } = catalog.data
      const lineNames = achievementLineNames(lines)

      return {
        ...selection.data,
        lines: lines
          .map(({ id, name }) => ({
            id,
            name,
            detail: id === mainLineId ? "Main line" : "Line",
          }))
          .sort(byName),
        achievements: achievements.data
          .map(({ id, info }) => ({
            id,
            name: info.name,
            color: colorHex(info.color),
            detail: lineNames.get(id) ?? `Achievement #${id}`,
          }))
          .sort(byName),
      }
    },
  })
