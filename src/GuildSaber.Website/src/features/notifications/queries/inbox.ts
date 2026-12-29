import {
  infiniteQueryOptions,
  queryOptions,
  type QueryClient,
} from "@tanstack/react-query"
import { isDefined } from "remeda"
import {
  getNotifications,
  getNotificationSummary,
  type GetNotificationsData,
  type NotificationId,
  type PlayerId,
} from "@/client"
import { resetStaleSession } from "@/features/auth/queries/session"

export const notificationsKey = (playerId?: PlayerId) =>
  ["notifications", playerId] as const

export const notificationFeedKey = (playerId?: PlayerId) =>
  [...notificationsKey(playerId), "feed"] as const

// Another tab can change the session cookie while this tab still shows the previous player.
export function requireInboxOwner<T extends { playerId: PlayerId }>(
  result: { data?: T; response?: Response },
  playerId: PlayerId | undefined,
  client: QueryClient,
) {
  if (isDefined(result.data?.playerId) && result.data.playerId === playerId) {
    return result.data
  }

  if (result.response?.status === 401 || result.data) {
    void resetStaleSession(client, playerId)
  }

  throw new Error("Could not load notifications.")
}

export const notificationSummaryOptions = (playerId?: PlayerId) =>
  queryOptions({
    queryKey: [...notificationsKey(playerId), "summary"] as const,
    enabled: isDefined(playerId),
    gcTime: 0,
    refetchInterval: 60_000,
    refetchOnWindowFocus: "always",
    queryFn: async ({ client, signal }) =>
      requireInboxOwner(
        await getNotificationSummary({ signal, cache: "no-store" }),
        playerId,
        client,
      ),
  })

export const notificationFeedOptions = (
  playerId: PlayerId,
  filters: GetNotificationsData["query"],
) =>
  infiniteQueryOptions({
    queryKey: [...notificationFeedKey(playerId), filters] as const,
    gcTime: 0,
    staleTime: 0,
    initialPageParam: undefined as NotificationId | undefined,
    queryFn: async ({ client, pageParam, signal }) =>
      requireInboxOwner(
        await getNotifications({
          signal,
          cache: "no-store",
          query: { ...filters, beforeId: pageParam },
        }),
        playerId,
        client,
      ),
    select: ({ pages }) => pages.flatMap((page) => page.data),
    getNextPageParam: (page) => page.nextBeforeId ?? undefined,
  })
