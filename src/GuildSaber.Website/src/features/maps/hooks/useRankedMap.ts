import { useQuery } from "@tanstack/react-query"
import { getRankedMap } from "@/client"
import {
  getGuildExtendedOptions,
  getRankedMapQueryKey,
} from "@/client/@tanstack/react-query.gen"
import { useSession } from "@/features/auth/hooks/useSession"

export const useRankedMap = (mapId?: string) => {
  const { data: session, isPending: isSessionPending } = useSession()

  // Hidden achievements depend on the viewer. The map's guild is unknown until the first response.
  const memberships = session?.members.map(({ guildId, editedAt }) => [
    guildId,
    editedAt,
  ])
  const path = { rankedMapId: mapId ?? "" }

  const { data: map, isLoading } = useQuery({
    queryKey: [
      ...getRankedMapQueryKey({ path }),
      session?.player.id,
      memberships,
    ],
    queryFn: async ({ signal }) => {
      const { data } = await getRankedMap({ path, signal, throwOnError: true })

      return data
    },
    enabled: Boolean(mapId) && !isSessionPending,
    placeholderData: undefined,
    gcTime: 0,
  })

  const { data: guild, isError: isGuildError } = useQuery({
    ...getGuildExtendedOptions({
      path: { guildId: String(map?.guildId ?? "") },
    }),
    enabled: Boolean(map),
    placeholderData: undefined,
  })

  return { map, guild, isLoading: isSessionPending || isLoading, isGuildError }
}
