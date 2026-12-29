import { useMutation, useQueryClient } from "@tanstack/react-query"
import { useNavigate } from "@tanstack/react-router"
import { toast } from "sonner"
import { logout, type PlayerId } from "@/client"
import { sessionOptions } from "@/features/auth/queries/session"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { notificationsKey } from "@/features/notifications/queries/inbox"

export const useLogout = (playerId: PlayerId) => {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const clearGuildsStore = useGuildsStore((state) => state.clear)

  return useMutation({
    mutationFn: async () => {
      const { response } = await logout({ retry: 0 })

      if (!response?.ok && response?.status !== 401) {
        throw new Error("Could not confirm logout.")
      }
    },
    onSuccess: async () => {
      const { queryKey } = sessionOptions()

      await queryClient.cancelQueries({ queryKey })
      queryClient.setQueryData(queryKey, null)
      queryClient.removeQueries({ queryKey: notificationsKey(playerId) })
      clearGuildsStore()
      await navigate({ to: "/auth", replace: true })
    },
    onError: () =>
      toast.error("You may still be signed in. Try logging out again."),
  })
}
