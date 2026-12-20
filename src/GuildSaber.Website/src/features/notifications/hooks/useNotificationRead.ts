import { useMutation, useQueryClient } from "@tanstack/react-query"
import { toast } from "sonner"
import {
  markNotificationsRead,
  setNotificationRead,
  type MarkNotificationsRead,
  type PlayerId,
  type PlayerNotification,
} from "@/client"
import { notificationsKey } from "@/features/notifications/utils/queries"

type ReadChange =
  | Pick<PlayerNotification, "id" | "read">
  | MarkNotificationsRead

const updateReadStatus = async (change: ReadChange) => {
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
}

export const useNotificationRead = (playerId: PlayerId) => {
  const client = useQueryClient()

  return useMutation({
    mutationFn: updateReadStatus,
    onSuccess: () =>
      client.invalidateQueries({ queryKey: notificationsKey(playerId) }),
    onError: () => toast.error("Could not update notifications. Try again."),
  })
}
