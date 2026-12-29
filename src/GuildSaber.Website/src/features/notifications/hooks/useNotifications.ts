import { useInfiniteQuery, useQueryClient } from "@tanstack/react-query"
import type { GetNotificationsData, PlayerId } from "@/client"
import {
  notificationFeedOptions,
  notificationsKey,
} from "@/features/notifications/queries/inbox"

export const useNotifications = (
  playerId: PlayerId,
  filters: GetNotificationsData["query"],
) => {
  const client = useQueryClient()
  const feed = useInfiniteQuery(notificationFeedOptions(playerId, filters))

  const refresh = () =>
    client.invalidateQueries({ queryKey: notificationsKey(playerId) })

  return { feed, refresh }
}
