import type { Guild } from "@/client"
import { getPlayerExtendedAtMeQueryKey, joinGuildAtMeMutation } from "@/client/@tanstack/react-query.gen"
import { Button } from "@/components/ui/button"
import { Field, FieldDescription, FieldLabel } from "@/components/ui/field"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import { useSession } from "@/features/auth/hooks/useSession"
import { GuildDeparture } from "@/features/guilds/components/GuildDeparture"
import { isJoined } from "@/features/guilds/membership"
import { useMutation, useQueryClient } from "@tanstack/react-query"
import { Check, Clock3, LoaderCircle } from "lucide-react"
import { useId, useState } from "react"
import { Link } from "react-router"
import { toast } from "sonner"

const introductionLimit = 1000

export function GuildMembership({ guild }: { guild: Guild }) {
  const { data: session, isPending } = useSession()
  const member = session?.members.find((candidate) => candidate.guildId === guild.id)
  const client = useQueryClient()
  const [open, setOpen] = useState(false)
  const [introduction, setIntroduction] = useState("")
  const fieldId = useId()
  const refresh = () => client.invalidateQueries({ queryKey: getPlayerExtendedAtMeQueryKey() })

  const join = useMutation({
    ...joinGuildAtMeMutation(),
    onSuccess: (result) => {
      setOpen(false)
      setIntroduction("")
      toast.success(
        result.joinState === "Requested" ? `Application sent to ${guild.info.name}` : `You joined ${guild.info.name}`,
      )

      return refresh()
    },
    onError: (error) => {
      if (!error || typeof error !== "object") {
        toast.error("Could not join this guild. Try again.")

        return
      }

      if ("joinState" in error) {
        setOpen(false)
        void refresh()
        toast.info("Your membership status changed. Check the latest status.")

        return
      }

      const validation =
        "errors" in error
          ? Object.values(error.errors ?? {})
              .flat()
              .join(" ")
          : undefined
      toast.error(validation || ("detail" in error && error.detail) || "Could not join this guild. Try again.")
    },
  })

  if (!session) {
    return isPending ? null : (
      <Button asChild className="max-lg:h-11">
        <Link to="/auth">{guild.requirements.requireSubmission ? "Sign in to apply" : "Sign in to join"}</Link>
      </Button>
    )
  }

  if (member && (isJoined(member) || member.joinState === "Requested")) {
    return (
      <div className="flex flex-wrap items-center gap-x-1 @min-[15rem]:justify-end">
        <span
          className="flex items-center gap-1.5 text-sm @max-[20rem]:text-xs @max-[32rem]:[&_svg]:hidden"
          role="status"
        >
          {member.joinState === "Requested" ? (
            <>
              <Clock3 className="size-4 shrink-0" aria-hidden />
              <span className="@max-[32rem]:sr-only">Application pending</span>
              <span className="hidden @max-[32rem]:inline" aria-hidden>
                Pending
              </span>
            </>
          ) : (
            <>
              <Check className="size-4 text-emerald-700 dark:text-emerald-400" aria-hidden /> Joined
            </>
          )}
        </span>
        {/* A review in another tab must close the original confirmation, never turn a withdrawal into a leave. */}
        <GuildDeparture key={member.editedAt} member={member} guildName={guild.info.name} />
      </div>
    )
  }

  if (member?.joinState === "Banned") {
    return <span className="text-muted-foreground text-sm">Banned from this guild</span>
  }

  if (member?.joinState === "Invited") {
    return <span className="text-muted-foreground text-sm">Invited</span>
  }

  const path = { guildId: String(guild.id) }

  if (!guild.requirements.requireSubmission) {
    return (
      <Button
        aria-label={`Join ${guild.info.name}`}
        className="min-w-20 max-lg:h-11"
        disabled={join.isPending}
        onClick={() => join.mutate({ path })}
      >
        {join.isPending && <LoaderCircle className="animate-spin" />} Join
      </Button>
    )
  }

  const refused = member?.joinState === "Refused"
  const action = refused ? "Apply again to" : "Apply to join"

  return (
    <div className="flex flex-wrap items-center gap-2 @min-[15rem]:flex-col @min-[15rem]:items-end @min-[15rem]:gap-1">
      {refused && <p className="text-muted-foreground text-xs">Application refused</p>}
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button className="max-lg:h-11 @max-[20rem]:px-3" aria-label={`${action} ${guild.info.name}`}>
            {refused ? (
              "Apply again"
            ) : (
              <span>
                Apply<span className="@max-[20rem]:hidden"> to join</span>
              </span>
            )}
          </Button>
        </PopoverTrigger>
        <PopoverContent
          align="end"
          collisionPadding={12}
          className="max-h-(--radix-popover-content-available-height) w-88 max-w-[calc(100vw-1.5rem)] overflow-y-auto"
          aria-label="Guild application"
        >
          <form
            className="grid gap-4"
            onSubmit={(event) => {
              event.preventDefault()
              join.mutate({ path, body: { introduction: introduction.trim() || null } })
            }}
          >
            <h2 className="font-semibold wrap-anywhere">Apply to {guild.info.name}</h2>
            <Field className="gap-1.5">
              <FieldLabel htmlFor={fieldId}>Introduction (optional)</FieldLabel>
              <textarea
                id={fieldId}
                aria-describedby={`${fieldId}-hint`}
                maxLength={introductionLimit}
                rows={4}
                className="border-input focus-visible:ring-ring/50 min-h-20 w-full rounded-md border bg-transparent px-3 py-2 text-base outline-none focus-visible:ring-[3px] md:text-sm"
                value={introduction}
                onChange={(event) => setIntroduction(event.target.value)}
                disabled={join.isPending}
              />
              <FieldDescription className="text-xs" id={`${fieldId}-hint`}>
                Tell the guild reviewers why you’d like to join. Their decision appears in Notifications.
              </FieldDescription>
            </Field>
            <div className="flex flex-wrap justify-end gap-2">
              <Button variant="ghost" type="button" className="max-lg:h-11" onClick={() => setOpen(false)}>
                Cancel
              </Button>
              <Button type="submit" className="max-lg:h-11" disabled={join.isPending}>
                {join.isPending && <LoaderCircle className="animate-spin" />}
                Send application
              </Button>
            </div>
          </form>
        </PopoverContent>
      </Popover>
    </div>
  )
}
