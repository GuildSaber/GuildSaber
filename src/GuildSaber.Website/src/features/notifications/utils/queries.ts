import type { PlayerId } from "@/client"

export const notificationsKey = (playerId?: PlayerId) =>
  ["notifications", playerId] as const

export const notificationSummaryKey = (playerId?: PlayerId) =>
  [...notificationsKey(playerId), "summary"] as const

export const notificationFeedKey = (playerId?: PlayerId) =>
  [...notificationsKey(playerId), "feed"] as const

// Another tab can change the session cookie while this tab still shows the previous player.
export function requireInboxOwner<T extends { playerId: PlayerId }>(
  result: { data?: T; response?: Response },
  playerId: PlayerId | undefined,
  refreshSession: () => void,
) {
  if (
    result.data?.playerId !== undefined &&
    result.data.playerId === playerId
  ) {
    return result.data
  }

  if (result.response?.status === 401 || result.data) {
    refreshSession()
  }

  throw new Error("Could not load notifications.")
}
