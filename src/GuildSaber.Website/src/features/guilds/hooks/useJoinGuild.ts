import { useMutation, useQueryClient } from "@tanstack/react-query"
import { useNavigate } from "@tanstack/react-router"
import { isDefined, isPlainObject } from "remeda"
import { toast } from "sonner"
import type { Guild } from "@/client"
import { joinGuildAtMeMutation } from "@/client/@tanstack/react-query.gen"
import { sessionOptions } from "@/features/auth/queries/session"
import { apiErrorMessage } from "@/lib/apiError"

interface Options {
  onSuccess?: () => void
  onDismiss?: () => void
}

export const useJoinGuild = (
  guild: Guild,
  { onSuccess, onDismiss }: Options = {},
) => {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const refreshSession = () =>
    queryClient.invalidateQueries({ queryKey: sessionOptions().queryKey })

  const { mutate, isPending } = useMutation({
    // Let the generated client read validation and conflict bodies before Ky consumes them.
    ...joinGuildAtMeMutation({ kyOptions: { throwHttpErrors: false } }),
    onSuccess: (member) => {
      onDismiss?.()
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

      if (!isPlainObject(error)) {
        toast.error(fallback)

        return
      }

      if ("joinState" in error) {
        onDismiss?.()
        void refreshSession()
        toast.info("Your membership status changed. Check the latest status.")

        return
      }

      const errors = "errors" in error ? error.errors : undefined

      if (errors?.beatLeaderId) {
        onDismiss?.()
        toast.error(errors.beatLeaderId.join(" "), {
          action: {
            label: "Accounts",
            onClick: () =>
              void navigate({ to: "/auth", hash: "linked-accounts" }),
          },
        })

        return
      }

      toast.error(apiErrorMessage(error, fallback))
    },
  })

  const join = (introduction?: string) => {
    const path = { guildId: String(guild.id) }
    const body = !isDefined(introduction)
      ? undefined
      : { introduction: introduction.trim() || null }

    mutate({ path, body })
  }

  return { join, isPending }
}
