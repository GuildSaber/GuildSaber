import type { QueryClient, QueryKey } from "@tanstack/react-query"
import type { PlayerExtended, PlayerId } from "@/client"

export const resetStaleSession = (
  client: QueryClient,
  queryKey: QueryKey,
  playerId?: PlayerId,
) => {
  if (
    playerId !== undefined &&
    client.getQueryData<PlayerExtended | null>(queryKey)?.player.id === playerId
  ) {
    // Invalidation alone leaves the previous account visible if the refresh fails.
    return client.resetQueries({ queryKey, exact: true })
  }
}
