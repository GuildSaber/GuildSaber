import { useInfiniteQuery, useQueryClient } from "@tanstack/react-query"
import {
  getNotifications,
  type GetNotificationsData,
  type NotificationId,
  type PlayerId,
} from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { resetStaleSession } from "@/features/auth/utils/sessionCache"
import {
  notificationFeedKey,
  notificationsKey,
  requireInboxOwner,
} from "@/features/notifications/utils/queries"

export const useNotifications = (
  playerId: PlayerId,
  filters: GetNotificationsData["query"],
) => {
  const client = useQueryClient()

  const feed = useInfiniteQuery({
    queryKey: [...notificationFeedKey(playerId), filters],
    placeholderData: undefined,
    gcTime: 0,
    staleTime: 0,
    initialPageParam: undefined as NotificationId | undefined,
    queryFn: async ({ pageParam, signal }) =>
      requireInboxOwner(
        await getNotifications({
          signal,
          cache: "no-store",
          query: { ...filters, beforeId: pageParam },
        }),
        playerId,
        () =>
          void resetStaleSession(
            client,
            getPlayerExtendedAtMeQueryKey(),
            playerId,
          ),
      ),
    select: ({ pages }) => pages.flatMap((page) => page.data),
    getNextPageParam: (page) => page.nextBeforeId ?? undefined,
  })

  const refresh = () =>
    client.invalidateQueries({ queryKey: notificationsKey(playerId) })

  return { feed, refresh }
}
