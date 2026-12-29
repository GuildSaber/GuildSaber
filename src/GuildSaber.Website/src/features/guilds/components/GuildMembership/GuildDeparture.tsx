import { useMutation, useQueryClient } from "@tanstack/react-query"
import { DoorOpen, LoaderCircle } from "lucide-react"
import { useState } from "react"
import { toast } from "sonner"
import type { DepartGuild, Guild } from "@/client"
import { departGuildAtMeMutation } from "@/client/@tanstack/react-query.gen"
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from "@/components/ui/alert-dialog"
import { Button } from "@/components/ui/button"
import { sessionOptions } from "@/features/auth/queries/session"
import { DepartureType } from "@/features/guilds/utils/membership"
import { apiErrorMessage } from "@/lib/apiError"

interface Props {
  guild: Guild
  body: DepartGuild
  destructive: boolean
}

const GuildDeparture = ({ guild, body, destructive }: Props) => {
  const queryClient = useQueryClient()

  const [open, setOpen] = useState(false)

  const guildName = guild.info.name
  const withdraw = body.type === DepartureType.Withdraw
  const label = withdraw
    ? `Withdraw application to ${guildName}`
    : `Leave ${guildName}`
  const title = withdraw
    ? `Withdraw your application to ${guildName}?`
    : `Leave ${guildName}?`

  const { mutate, isPending } = useMutation({
    // Let the generated client read the error body before Ky consumes it.
    ...departGuildAtMeMutation({
      retry: 0,
      kyOptions: { throwHttpErrors: false },
    }),
    onSuccess: () => {
      toast.success(
        withdraw
          ? `Application to ${guildName} withdrawn`
          : `You left ${guildName}`,
      )
    },
    onError: (error) => {
      const status = Number(error.status)

      if (status === 404 || status === 409) {
        toast.info("Your membership changed. Check the latest status.")

        return
      }

      toast.error(
        apiErrorMessage(
          error,
          "Could not confirm the change. Check your membership before trying again.",
        ),
      )
    },
    onSettled: () => {
      setOpen(false)

      return queryClient.invalidateQueries({
        queryKey: sessionOptions().queryKey,
      })
    },
  })

  const handleConfirm = () => {
    mutate({ path: { guildId: String(guild.id) }, body })
  }

  const handleEscape = (event: KeyboardEvent) => {
    if (isPending) {
      event.preventDefault()
    }
  }

  return (
    <AlertDialog open={open} onOpenChange={setOpen}>
      <AlertDialogTrigger asChild>
        <Button
          variant="ghost"
          size={destructive ? "default" : "sm"}
          className={
            destructive
              ? "min-w-20 gap-1.5 text-red-700 hover:bg-destructive/10 hover:text-red-700 focus-visible:ring-destructive/40 max-lg:h-11 dark:text-red-400 dark:hover:bg-destructive/15 dark:hover:text-red-400"
              : "min-w-11 px-2 text-muted-foreground hover:text-destructive max-lg:h-11 @max-[20rem]:px-1 @max-[20rem]:text-xs"
          }
          disabled={isPending}
          aria-label={label}
        >
          {destructive && <DoorOpen className="size-5" aria-hidden />}
          {body.type}
        </Button>
      </AlertDialogTrigger>

      <AlertDialogContent
        className="max-h-[calc(100dvh-2rem)] overflow-y-auto"
        onEscapeKeyDown={handleEscape}
      >
        <AlertDialogHeader>
          <AlertDialogTitle className="wrap-anywhere">{title}</AlertDialogTitle>
          <AlertDialogDescription>
            {withdraw ? (
              "This deletes your pending application and introduction. You can apply again."
            ) : (
              <>
                You’ll lose your team roles, rankings, points, achievement
                progress and card choices in every context of this guild. Your
                scores and score decisions stay on record. To return, you’ll
                need to join or apply again.
              </>
            )}
          </AlertDialogDescription>
        </AlertDialogHeader>

        <AlertDialogFooter>
          <AlertDialogCancel className="max-lg:h-11" disabled={isPending}>
            {withdraw ? "Keep application" : "Stay in guild"}
          </AlertDialogCancel>

          <Button
            type="button"
            className="max-lg:h-11"
            variant="destructive"
            disabled={isPending}
            onClick={handleConfirm}
          >
            {isPending && <LoaderCircle className="animate-spin" aria-hidden />}
            {withdraw ? "Withdraw application" : "Leave guild"}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}

export default GuildDeparture
