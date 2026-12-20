import { useMutation, useQueryClient } from "@tanstack/react-query"
import { toast } from "sonner"
import type { Guild } from "@/client"
import {
  getPlayerExtendedAtMeQueryKey,
  joinGuildAtMeMutation,
} from "@/client/@tanstack/react-query.gen"

interface Options {
  onSuccess?: () => void
  onConflict?: () => void
}

export const useJoinGuild = (
  guild: Guild,
  { onSuccess, onConflict }: Options = {},
) => {
  const queryClient = useQueryClient()
  const refreshSession = () =>
    queryClient.invalidateQueries({ queryKey: getPlayerExtendedAtMeQueryKey() })

  const { mutate, isPending } = useMutation({
    // Let the generated client read validation and conflict bodies before Ky consumes them.
    ...joinGuildAtMeMutation({ kyOptions: { throwHttpErrors: false } }),
    onSuccess: (member) => {
      onSuccess?.()

      const requested = member.joinState === "Requested"
      toast.success(
        requested
          ? `Application sent to ${guild.info.name}`
          : `You joined ${guild.info.name}`,
      )

      return refreshSession()
    },
    onError: (error) => {
      const fallback = "Could not join this guild. Try again."

      if (!error || typeof error !== "object") {
        toast.error(fallback)

        return
      }

      if ("joinState" in error) {
        onConflict?.()
        void refreshSession()
        toast.info("Your membership status changed. Check the latest status.")

        return
      }

      const validation =
        "errors" in error
          ? Object.values(error.errors ?? {})
              .flat()
              .join(" ")
          : undefined

      toast.error(validation || error.detail || fallback)
    },
  })

  const join = (introduction?: string) => {
    const path = { guildId: String(guild.id) }
    const body =
      introduction === undefined
        ? undefined
        : { introduction: introduction.trim() || null }

    mutate({ path, body })
  }

  return { join, isPending }
}
