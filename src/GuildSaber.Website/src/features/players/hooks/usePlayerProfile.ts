import { useQuery } from "@tanstack/react-query"
import { sortBy } from "remeda"
import { useSession } from "@/features/auth/hooks/useSession"
import { isJoined } from "@/features/guilds/utils/membership"
import { playerProfileOptions } from "@/features/players/queries/profile"

export const usePlayerProfile = (playerId: string) => {
  const id = Number(playerId)

  const isValid = /^[1-9]\d*$/.test(playerId) && id <= 0x7fff_ffff

  const session = useSession({ enabled: isValid })

  const viewerId = session.data?.player.id

  const isSelf = viewerId === id
  const shouldFetch = isValid && session.isSuccess && !isSelf

  const profile = useQuery({
    ...playerProfileOptions(playerId, viewerId),
    enabled: shouldFetch,
  })

  const data = isSelf ? session.data : profile.data

  const members = sortBy(
    data?.members.filter(isJoined) ?? [],
    (member) => Number(member.priority),
    (member) => member.guildId,
  )

  const isLoading = isValid && (session.isPending || profile.isLoading)
  const isError = isValid && (session.isError || profile.isError)

  return {
    player: isValid ? data?.player : undefined,
    viewer: session.data ?? null,
    members,
    isLoading,
    isError,
  }
}
