import {
  getNotifications,
  getNotificationSummary,
  markNotificationsRead,
  setNotificationRead,
  type GetNotificationsData,
  type MarkNotificationsRead,
  type NotificationId,
  type PlayerId,
  type PlayerNotification,
} from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { useInfiniteQuery, useMutation, useQueryClient, useQuery } from "@tanstack/react-query"
import { useEffect, useRef } from "react"
import { toast } from "sonner"
import { requireInboxOwner, resetStaleSession } from "./notifications"

export const notificationsKey = (playerId?: PlayerId) => ["notifications", playerId] as const

const feedKey = (playerId?: PlayerId) => [...notificationsKey(playerId), "feed"] as const

export function useNotificationSummary(playerId?: PlayerId) {
  const client = useQueryClient()
  const summary = useQuery({
    queryKey: [...notificationsKey(playerId), "summary"],
    enabled: playerId !== undefined,
    placeholderData: undefined,
    gcTime: 0,
    refetchInterval: 60_000,
    refetchOnWindowFocus: "always",
    queryFn: async ({ signal }) =>
      requireInboxOwner(
        await getNotificationSummary({ signal, cache: "no-store" }),
        playerId,
        () => void resetStaleSession(client, getPlayerExtendedAtMeQueryKey(), playerId),
      ),
  })

  const previous = useRef(summary.data)
  useEffect(() => {
    const current = summary.data
    const prior = previous.current
    previous.current = current

    if (!current || prior?.playerId !== current.playerId || prior === current) {
      return
    }

    // An application may have been decided while the guild page or setup stepper is open.
    if (prior.latestId !== current.latestId) {
      void client.invalidateQueries({ queryKey: getPlayerExtendedAtMeQueryKey() })
    }

    void client.invalidateQueries({ queryKey: feedKey(playerId) }, { cancelRefetch: false })
  }, [client, playerId, summary.data])

  return summary
}

export function useNotifications(playerId: PlayerId, filters: GetNotificationsData["query"]) {
  const client = useQueryClient()

  return useInfiniteQuery({
    queryKey: [...feedKey(playerId), filters],
    placeholderData: undefined,
    gcTime: 0,
    staleTime: 0,
    initialPageParam: undefined as NotificationId | undefined,
    queryFn: async ({ pageParam, signal }) =>
      requireInboxOwner(
        await getNotifications({ signal, cache: "no-store", query: { ...filters, beforeId: pageParam } }),
        playerId,
        () => void resetStaleSession(client, getPlayerExtendedAtMeQueryKey(), playerId),
      ),
    getNextPageParam: (page) => page.nextBeforeId ?? undefined,
  })
}

type ReadChange = Pick<PlayerNotification, "id" | "read"> | MarkNotificationsRead

export function useNotificationRead(playerId: PlayerId) {
  const client = useQueryClient()

  return useMutation({
    mutationFn: async (change: ReadChange) => {
      if ("id" in change) {
        await setNotificationRead({
          path: { notificationId: change.id },
          body: { read: change.read },
          throwOnError: true,
        })

        return change.read ? "Marked as read." : "Marked as unread."
      }

      await markNotificationsRead({ body: change, throwOnError: true })

      return "Notifications marked as read."
    },
    onSuccess: () => client.invalidateQueries({ queryKey: notificationsKey(playerId) }),
    onError: () => toast.error("Could not update notifications. Try again."),
  })
}
