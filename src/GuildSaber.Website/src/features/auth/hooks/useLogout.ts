import { useMutation, useQueryClient } from "@tanstack/react-query"
import { toast } from "sonner"
import { logout, type PlayerId } from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { notificationsKey } from "@/features/notifications/utils/queries"

export const useLogout = (playerId: PlayerId) => {
  const queryClient = useQueryClient()
  const clearGuildsStore = useGuildsStore((state) => state.clear)

  return useMutation({
    mutationFn: async () => {
      const { response } = await logout({ retry: 0 })

      if (!response?.ok && response?.status !== 401) {
        throw new Error("Could not confirm logout.")
      }
    },
    onSuccess: async () => {
      const queryKey = getPlayerExtendedAtMeQueryKey()

      await queryClient.cancelQueries({ queryKey })
      queryClient.setQueryData(queryKey, null)
      queryClient.removeQueries({ queryKey: notificationsKey(playerId) })
      clearGuildsStore()
    },
    onError: () =>
      toast.error("You may still be signed in. Try logging out again."),
  })
}
