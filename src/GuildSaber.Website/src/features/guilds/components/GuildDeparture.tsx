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

export function GuildDeparture({ member, guildName }: { member: Member; guildName: string }) {
  const [open, setOpen] = useState(false)
  const client = useQueryClient()
  const body = departureRequest(member)
  const withdraw = body?.type === "Withdraw"
  const title = withdraw ? `Withdraw your application to ${guildName}?` : `Leave ${guildName}?`

  const depart = useMutation({
    ...departGuildAtMeMutation({ retry: 0 }),
    onSuccess: () => {
      toast.success(withdraw ? `Application to ${guildName} withdrawn` : `You left ${guildName}`)
    },
    onError: (error) => {
      if (Number(error?.status) === 404 || Number(error?.status) === 409) {
        toast.info("Your membership changed. Check the latest status.")

        return
      }

      toast.error(error?.detail || "Could not confirm the change. Check your membership before trying again.")
    },
    onSettled: () => {
      setOpen(false)

      return client.invalidateQueries({ queryKey: getPlayerExtendedAtMeQueryKey() })
    },
  })

  if (!body) {
    return null
  }

  return (
    <AlertDialog open={open} onOpenChange={setOpen}>
      <AlertDialogTrigger asChild>
        <Button
          variant="ghost"
          size="sm"
          className="text-muted-foreground hover:text-destructive min-w-11 px-2 max-lg:h-11 @max-[20rem]:px-1 @max-[20rem]:text-xs"
          disabled={depart.isPending}
          aria-label={withdraw ? `Withdraw application to ${guildName}` : `Leave ${guildName}`}
        >
          {withdraw ? "Withdraw" : "Leave"}
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent
        className="max-h-[calc(100dvh-2rem)] overflow-y-auto"
        onEscapeKeyDown={(event) => {
          if (depart.isPending) {
            event.preventDefault()
          }
        }}
      >
        <AlertDialogHeader>
          <AlertDialogTitle className="wrap-anywhere">{title}</AlertDialogTitle>
          <AlertDialogDescription>
            {withdraw
              ? "This deletes your pending application and introduction. You can apply again."
              : "You’ll lose your team roles, rankings, points, achievement progress and card choices in every context of this guild. Your scores and score decisions stay on record. To return, you’ll need to join or apply again."}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel className="max-lg:h-11" disabled={depart.isPending}>
            {withdraw ? "Keep application" : "Stay in guild"}
          </AlertDialogCancel>
          <Button
            type="button"
            className="max-lg:h-11"
            variant="destructive"
            disabled={depart.isPending}
            onClick={() => depart.mutate({ path: { guildId: String(member.guildId) }, body })}
          >
            {depart.isPending && <LoaderCircle className="animate-spin" aria-hidden />}
            {withdraw ? "Withdraw application" : "Leave guild"}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
