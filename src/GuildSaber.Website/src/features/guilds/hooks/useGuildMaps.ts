import { useQuery, type QueryClient } from "@tanstack/react-query"
import { useRef } from "react"
import { isDefined } from "remeda"
import type {
  ContextId,
  GuildExtended,
  GuildId,
  PlayerId,
  RankedMapSimple,
  RankedScore,
} from "@/client"
import { useSession } from "@/features/auth/hooks/useSession"
import { resetStaleSession } from "@/features/auth/queries/session"
import {
  guildMapsOptions,
  guildMapsWithScoresOptions,
  type GuildMapParams,
} from "@/features/guilds/queries/maps"
import { selectGuildMapScore } from "@/features/guilds/utils/guildMapScores"
import { leaderboardPoints } from "@/features/maps/utils/leaderboardPoints"

const useGuildMapSession = (guildId: GuildId) => {
  const session = useSession()
  const refreshedFor = useRef<PlayerId>(undefined)

  const membership = session.data?.members.find(
    (member) => member.guildId === guildId,
  )

  const resetGuard = () => {
    refreshedFor.current = undefined
  }

  const onSessionMismatch = (client: QueryClient, playerId?: PlayerId) => {
    // A refresh can return the same player rejected by the scores endpoint.
    if (refreshedFor.current !== playerId) {
      refreshedFor.current = playerId
      void resetStaleSession(client, playerId)
    }
  }

  return {
    session,
    resetGuard,
    viewer: {
      playerId: session.data?.player.id,
      editedAt: membership?.editedAt,
      onSessionMismatch,
      onVerified: resetGuard,
    },
  }
}

interface GuildMapEntry {
  rankedMap: RankedMapSimple
  rankedScores: RankedScore[]
}

const guildMapRow = (
  guild: GuildExtended,
  { rankedMap, rankedScores }: GuildMapEntry,
  status: GuildMapParams["scoreStatus"],
) => {
  const { contextPoints } = leaderboardPoints(guild, rankedMap.contextId, "")
  const selected = selectGuildMapScore(rankedScores, contextPoints, status)

  return {
    rankedMap,
    rankedScore: selected?.rankedScore,
    point: contextPoints.length > 1 ? selected?.point : undefined,
  }
}

export const useGuildMaps = (
  guild: GuildExtended,
  contextId: ContextId,
  filters: GuildMapParams,
) => {
  const { session, viewer, resetGuard } = useGuildMapSession(guild.guild.id)
  const maps = useQuery(
    guildMapsOptions(session.data === null ? contextId : undefined, filters),
  )
  const mapsWithScores = useQuery(
    guildMapsWithScoresOptions(contextId, filters, viewer),
  )

  const result = session.data ? mapsWithScores : maps
  const page = result.data

  const hasSessionError = !isDefined(session.data) && session.isError

  const retry = () => {
    resetGuard()
    void (hasSessionError ? session : result).refetch()
  }

  return {
    scores: page?.data?.map((row) =>
      guildMapRow(guild, row, filters.scoreStatus),
    ),
    totalCount: page?.totalCount,
    totalPages: Number(page?.totalPages ?? 1),
    isLoading: session.isPending || result.isLoading,
    isFetching: result.isFetching,
    isError: hasSessionError || result.isError,
    retry,
  }
}
