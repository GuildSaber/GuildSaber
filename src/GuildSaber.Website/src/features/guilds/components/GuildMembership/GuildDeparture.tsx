import type { Member } from "@/client"
import { departGuildAtMeMutation, getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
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
import { departureRequest } from "@/features/guilds/membership"
import { useMutation, useQueryClient } from "@tanstack/react-query"
import { LoaderCircle } from "lucide-react"
import { useState } from "react"
import { toast } from "sonner"

interface Props {
  member: Member
  guildName: string
}

const GuildDeparture = ({ member, guildName }: Props) => {
  const queryClient = useQueryClient()
  const [open, setOpen] = useState(false)

  const body = departureRequest(member)
  const withdraw = body?.type === "Withdraw"
  const title = withdraw ? `Withdraw your application to ${guildName}?` : `Leave ${guildName}?`

  const { mutate, isPending } = useMutation({
    // Let the generated client read the error body before Ky consumes it.
    ...departGuildAtMeMutation({ retry: 0, kyOptions: { throwHttpErrors: false } }),
    onSuccess: () => {
      toast.success(withdraw ? `Application to ${guildName} withdrawn` : `You left ${guildName}`)
    },
    onError: (error) => {
      const status = Number(error?.status)

      if (status === 404 || status === 409) {
        toast.info("Your membership changed. Check the latest status.")

        return
      }

      toast.error(error?.detail || "Could not confirm the change. Check your membership before trying again.")
    },
    onSettled: () => {
      setOpen(false)

      return queryClient.invalidateQueries({ queryKey: getPlayerExtendedAtMeQueryKey() })
    },
  })

  if (!body) {
    return null
  }

  const handleConfirm = () => {
    mutate({ path: { guildId: String(member.guildId) }, body })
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
          size="sm"
          className="text-muted-foreground hover:text-destructive min-w-11 px-2 max-lg:h-11 @max-[20rem]:px-1 @max-[20rem]:text-xs"
          disabled={isPending}
          aria-label={withdraw ? `Withdraw application to ${guildName}` : `Leave ${guildName}`}
        >
          {withdraw ? "Withdraw" : "Leave"}
        </Button>
      </AlertDialogTrigger>

      <AlertDialogContent className="max-h-[calc(100dvh-2rem)] overflow-y-auto" onEscapeKeyDown={handleEscape}>
        <AlertDialogHeader>
          <AlertDialogTitle className="wrap-anywhere">{title}</AlertDialogTitle>
          <AlertDialogDescription>
            {withdraw ? (
              "This deletes your pending application and introduction. You can apply again."
            ) : (
              <>
                You’ll lose your team roles, rankings, points, achievement progress and card choices in every context of
                this guild. Your scores and score decisions stay on record. To return, you’ll need to join or apply
                again.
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
