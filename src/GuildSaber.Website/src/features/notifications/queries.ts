import type { PlayerExtended, PlayerId } from "@/client"
import type { QueryClient, QueryKey } from "@tanstack/react-query"

export const notificationsKey = (playerId?: PlayerId) => ["notifications", playerId] as const

export const notificationSummaryKey = (playerId?: PlayerId) => [...notificationsKey(playerId), "summary"] as const

export const notificationFeedKey = (playerId?: PlayerId) => [...notificationsKey(playerId), "feed"] as const

export const resetStaleSession = (client: QueryClient, queryKey: QueryKey, playerId?: PlayerId) => {
  if (playerId !== undefined && client.getQueryData<PlayerExtended | null>(queryKey)?.player.id === playerId) {
    // Invalidation alone leaves the previous account's private messages visible if the refresh fails.
    return client.resetQueries({ queryKey, exact: true })
  }
}

// Another tab can change the session cookie while this tab still shows the previous player.
export function requireInboxOwner<T extends { playerId: PlayerId }>(
  result: { data?: T; response?: Response },
  playerId: PlayerId | undefined,
  refreshSession: () => void,
) {
  if (result.data?.playerId !== undefined && result.data.playerId === playerId) {
    return result.data
  }

  if (result.response?.status === 401 || result.data) {
    refreshSession()
  }

  throw new Error("Could not load notifications.")
}
