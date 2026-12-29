import { useQuery, useQueryClient } from "@tanstack/react-query"
import { useEffect, useRef } from "react"
import type { PlayerId } from "@/client"
import { sessionOptions } from "@/features/auth/queries/session"
import {
  notificationFeedKey,
  notificationSummaryOptions,
} from "@/features/notifications/queries/inbox"

export const useNotificationSummary = (playerId?: PlayerId) => {
  const client = useQueryClient()
  const summary = useQuery(notificationSummaryOptions(playerId))

  const previous = useRef(summary.data)

  useEffect(() => {
    const current = summary.data
    const prior = previous.current

    previous.current = current

    if (!current || prior?.playerId !== current.playerId || prior === current) {
      return
    }

    // An application may have been decided while the guild or account page is open.
    if (prior.latestId !== current.latestId) {
      void client.invalidateQueries({
        queryKey: sessionOptions().queryKey,
      })
    }

    void client.invalidateQueries(
      { queryKey: notificationFeedKey(playerId) },
      { cancelRefetch: false },
    )
  }, [client, playerId, summary.data])

  return summary
}
