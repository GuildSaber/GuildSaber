import { queryOptions } from "@tanstack/react-query"
import { getPlayerExtended, type PlayerId } from "@/client"
import { getPlayerExtendedQueryKey } from "@/client/@tanstack/react-query.gen"

export function playerProfileOptions(playerId: string, viewerId?: PlayerId) {
  const path = { playerId }

  return queryOptions({
    queryKey: [...getPlayerExtendedQueryKey({ path }), viewerId],
    queryFn: async ({ signal }) => {
      const { data, response, error } = await getPlayerExtended({
        path,
        signal,
        cache: "no-store",
      })

      if (response?.status === 404) {
        return null
      }

      if (!data) {
        throw new Error("Could not load player profile.", { cause: error })
      }

      return data
    },
    gcTime: 0,
  })
}
