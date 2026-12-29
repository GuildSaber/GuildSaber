import { useMutation, useQueryClient } from "@tanstack/react-query"
import { useRouter } from "@tanstack/react-router"
import { isDefined } from "remeda"
import { toast } from "sonner"
import type { PlayerExtended } from "@/client"
import { guildOptions } from "@/features/guilds/queries/guild"
import {
  contextSearch,
  defaultContextId,
  playerLink,
} from "@/features/guilds/utils/navigation"
import { usePlayerScoreFilters } from "@/features/players/hooks/usePlayerScoreFilters"
import {
  playerProgressOptions,
  playerScoresOptions,
  playerStatsOptions,
} from "@/features/players/queries/ranking"

interface Target {
  guildId: number
  contextId?: number
}

export const useSelectPlayerRanking = (
  playerId: number,
  viewer: PlayerExtended | null,
) => {
  const router = useRouter()
  const client = useQueryClient()
  const [filters] = usePlayerScoreFilters()

  const { mutate, isPending } = useMutation({
    mutationFn: async (target: Target) => {
      const { guildId } = target
      const guild = await client.query(guildOptions(guildId))

      const defaultId = defaultContextId(guild.contexts)
      const contextId = target.contextId ?? defaultId

      if (isDefined(contextId)) {
        const ranking = { guildId, contextId, playerId, viewer }

        // Each section handles its own errors once the guild is available.
        await Promise.allSettled([
          client.query(playerStatsOptions(playerId, contextId)),
          client.query(playerProgressOptions(ranking)),
          client.query(
            playerScoresOptions(ranking, {
              ...filters,
              page: 1,
              categories: [],
              matchAnyCategory: true,
            }),
          ),
        ])
      }

      return playerLink(playerId, target, defaultId)
    },
  })

  const selectRanking = (guildId: number, contextId?: number) => {
    const origin = router.state.location

    // Per-call callbacks run only for the latest selection while the profile is mounted.
    mutate(
      { guildId, contextId },
      {
        onSuccess: (link) => {
          if (router.state.location !== origin) {
            return
          }

          void router.navigate({
            ...link,
            search: (prev) => ({ ...contextSearch(prev), ...link.search }),
            resetScroll: false,
          })
        },
        onError: () =>
          toast.error("Could not load this guild. Please try again."),
      },
    )
  }

  return { selectRanking, isSwitching: isPending }
}
