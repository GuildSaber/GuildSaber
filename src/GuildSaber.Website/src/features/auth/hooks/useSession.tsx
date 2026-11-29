import { getPlayerExtendedAtMe } from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { useQuery } from "@tanstack/react-query"

export const useSession = (options: { enabled?: boolean; staleTime?: number } = {}) =>
  useQuery({
    queryKey: getPlayerExtendedAtMeQueryKey(),
    queryFn: async ({ signal }) => {
      const { data, response, error } = await getPlayerExtendedAtMe({ signal, cache: "no-store", retry: 0 })

      if (response?.status === 401) {
        return null
      }

      if (!data) {
        throw new Error("Could not load your GuildSaber session.", { cause: error })
      }

      return data
    },
    staleTime: 60 * 1_000,
    placeholderData: undefined,
    retry: 0,
    ...options,
  })
