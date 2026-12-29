import { queryOptions, type QueryClient } from "@tanstack/react-query"
import { isDefined } from "remeda"
import { getPlayerExtendedAtMe, type PlayerId } from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"

export const sessionOptions = () =>
  queryOptions({
    queryKey: getPlayerExtendedAtMeQueryKey(),
    queryFn: async ({ signal }) => {
      const { data, response, error } = await getPlayerExtendedAtMe({
        signal,
        cache: "no-store",
        retry: 0,
      })

      if (response?.status === 401) {
        return null
      }

      if (!data) {
        throw new Error("Could not load your GuildSaber session.", {
          cause: error,
        })
      }

      return data
    },
  })

export function clearExpiredSession(client: QueryClient, playerId: PlayerId) {
  client.setQueryData(sessionOptions().queryKey, (session) =>
    session?.player.id === playerId ? null : session,
  )
}

export function resetStaleSession(client: QueryClient, playerId?: PlayerId) {
  const { queryKey } = sessionOptions()

  if (
    isDefined(playerId) &&
    client.getQueryData(queryKey)?.player.id === playerId
  ) {
    // Invalidation alone leaves the previous account visible if the refresh fails.
    return client.resetQueries({ queryKey, exact: true })
  }
}
