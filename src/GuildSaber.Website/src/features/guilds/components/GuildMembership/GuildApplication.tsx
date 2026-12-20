import { LoaderCircle } from "lucide-react"
import { useId, useState, type SubmitEvent } from "react"
import type { Guild } from "@/client"
import { Button } from "@/components/ui/button"
import { Field, FieldDescription, FieldLabel } from "@/components/ui/field"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import { useJoinGuild } from "@/features/guilds/hooks/useJoinGuild"

const INTRODUCTION_LIMIT = 1000

interface Props {
  guild: Guild
  refused: boolean
}

const GuildApplication = ({ guild, refused }: Props) => {
  const [open, setOpen] = useState(false)
  const [introduction, setIntroduction] = useState("")
  const fieldId = useId()

  const { join, isPending } = useJoinGuild(guild, {
    onSuccess: () => {
      setOpen(false)
      setIntroduction("")
    },
    onConflict: () => setOpen(false),
  })

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    join(introduction)
  }

  const action = refused ? "Apply again to" : "Apply to join"

  return (
    <div className="flex flex-wrap items-center gap-2 @min-[15rem]:flex-col @min-[15rem]:items-end @min-[15rem]:gap-1">
      {refused && (
        <p className="text-xs text-muted-foreground">Application refused</p>
      )}

      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button
            className="max-lg:h-11 @max-[20rem]:px-3"
            aria-label={`${action} ${guild.info.name}`}
          >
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
          <form className="grid gap-4" onSubmit={handleSubmit}>
            <h2 className="font-semibold wrap-anywhere">
              Apply to {guild.info.name}
            </h2>

            <Field className="gap-1.5">
              <FieldLabel htmlFor={fieldId}>Introduction (optional)</FieldLabel>
              <textarea
                id={fieldId}
                aria-describedby={`${fieldId}-hint`}
                maxLength={INTRODUCTION_LIMIT}
                rows={4}
                className="min-h-20 w-full rounded-md border border-input bg-transparent px-3 py-2 text-base outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 md:text-sm"
                value={introduction}
                onChange={(event) => setIntroduction(event.target.value)}
                disabled={isPending}
              />
              <FieldDescription className="text-xs" id={`${fieldId}-hint`}>
                Tell the guild reviewers why you’d like to join. Their decision
                appears in Notifications.
              </FieldDescription>
            </Field>

            <div className="flex flex-wrap justify-end gap-2">
              <Button
                variant="ghost"
                type="button"
                className="max-lg:h-11"
                onClick={() => setOpen(false)}
              >
                Cancel
              </Button>
              <Button
                type="submit"
                className="max-lg:h-11"
                disabled={isPending}
              >
                {isPending && <LoaderCircle className="animate-spin" />}
                Send application
              </Button>
            </div>
          </form>
        </PopoverContent>
      </Popover>
    </div>
  )
}

export default GuildApplication
