import { useQuery, useQueryClient } from "@tanstack/react-query"
import { useEffect, useRef } from "react"
import { getNotificationSummary, type PlayerId } from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { resetStaleSession } from "@/features/auth/utils/sessionCache"
import {
  notificationFeedKey,
  notificationSummaryKey,
  requireInboxOwner,
} from "@/features/notifications/utils/queries"

export const useNotificationSummary = (playerId?: PlayerId) => {
  const client = useQueryClient()

  const summary = useQuery({
    queryKey: notificationSummaryKey(playerId),
    enabled: playerId !== undefined,
    placeholderData: undefined,
    gcTime: 0,
    refetchInterval: 60_000,
    refetchOnWindowFocus: "always",
    queryFn: async ({ signal }) =>
      requireInboxOwner(
        await getNotificationSummary({ signal, cache: "no-store" }),
        playerId,
        () =>
          void resetStaleSession(
            client,
            getPlayerExtendedAtMeQueryKey(),
            playerId,
          ),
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

    // An application may have been decided while the guild or account page is open.
    if (prior.latestId !== current.latestId) {
      void client.invalidateQueries({
        queryKey: getPlayerExtendedAtMeQueryKey(),
      })
    }

    void client.invalidateQueries(
      { queryKey: notificationFeedKey(playerId) },
      { cancelRefetch: false },
    )
  }, [client, playerId, summary.data])

  return summary
}
