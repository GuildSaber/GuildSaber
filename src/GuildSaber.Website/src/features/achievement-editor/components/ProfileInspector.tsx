import {
  ArrowDown,
  ArrowUp,
  Contact,
  Flag,
  Medal,
  Route,
  X,
} from "lucide-react"
import { useState, type SubmitEvent } from "react"
import type {
  AchievementLineDefinitionResponse,
  Defaults,
  Item,
} from "@/client"
import { Button } from "@/components/ui/button"
import {
  ChoicePicker,
  InspectorActions,
  InspectorHeader,
  type Choice,
} from "@/features/achievement-editor/components/InspectorControls"
import {
  useInspectorDraft,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import { byName } from "@/features/achievement-editor/utils/achievementDisplay"

interface Props {
  profile: Defaults
  lines: AchievementLineDefinitionResponse[]
  achievements: Array<Choice & { hidden: boolean }>
  busy: boolean
  initialDraft?: InspectorDraft<Item[]>
  onDraftChange: (draft: InspectorDraft<Item[]> | null) => void
  onClose: () => void
  onDiscard: () => void
  onSave: (items: Item[]) => Promise<void>
}

export const ProfileInspector = ({
  profile,
  lines,
  achievements,
  busy,
  initialDraft,
  onDraftChange,
  onClose,
  onDiscard,
  onSave,
}: Props) => {
  const { draft, dirty, changedRemotely, setDraft } = useInspectorDraft(
    profile.items,
    {
      initialDraft,
      picking: false,
      onDraftChange,
    },
  )
  const [error, setError] = useState<string | null>(null)
  const main = lines.find((line) => line.id === profile.mainLineId)
  const selectedLines = new Set(
    draft.flatMap((item) => (item.type === "Line" ? [item.lineId] : [])),
  )
  const selectedAchievements = new Set(
    draft.flatMap((item) =>
      item.type === "Achievement" ? [item.achievementId] : [],
    ),
  )
  const availableLines = lines
    .filter((line) => !selectedLines.has(line.id))
    .sort(byName)
    .map((line) => ({
      id: line.id,
      name: line.name,
      detail: line.id === profile.mainLineId ? "Main line" : undefined,
    }))
  const availableAchievements = achievements.filter(
    (achievement) => !selectedAchievements.has(achievement.id),
  )

  const change = (update: (items: Item[]) => Item[]) => {
    setError(null)
    setDraft(update)
  }

  const move = (from: number, to: number) =>
    change((items) => {
      const ordered = [...items]
      ordered.splice(from, 1)
      ordered.splice(to, 0, items[from])

      return ordered
    })

  const submit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    if (busy || !dirty || changedRemotely) {
      return
    }

    setError(null)

    try {
      await onSave(draft)
    } catch (requestError) {
      setError(
        requestError instanceof Error
          ? requestError.message
          : "The profile defaults could not be saved.",
      )
    }
  }

  return (
    <form onSubmit={submit} className="flex min-h-0 flex-1 flex-col">
      <InspectorHeader
        title="Profile defaults"
        icon={<Contact className="size-5" />}
        dirty={dirty}
        busy={busy}
        onClose={onClose}
      />
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        <fieldset disabled={busy} className="grid gap-4 p-4">
          <p className="text-xs leading-relaxed text-muted-foreground">
            Choose what members see on their <strong>/me</strong> card by
            default.
          </p>
          <div className="flex items-center gap-2 border-b pb-3 text-xs">
            <Flag
              className="size-4 shrink-0 text-muted-foreground"
              aria-hidden="true"
            />
            <span className="text-muted-foreground">Main line</span>
            <span className="ml-auto text-right font-medium wrap-anywhere">
              {main?.name ?? "None selected"}
            </span>
          </div>
          <section aria-label="Profile items" className="grid min-w-0 gap-2">
            <h3 className="text-xs font-semibold">
              {main ? "Below the headline" : "Profile items"}
            </h3>
            {draft.length === 0 ? (
              <p className="text-xs leading-relaxed text-muted-foreground">
                Add a line to show the current checkpoint, or an achievement to
                show progress.
              </p>
            ) : (
              <ol aria-label="Ordered profile items" className="divide-y">
                {draft.map((item, index) => {
                  const line = item.type === "Line"
                  const id = line ? item.lineId : item.achievementId
                  const choice = line
                    ? lines.find((entry) => entry.id === id)
                    : achievements.find((entry) => entry.id === id)
                  const name = choice?.name ?? `${item.type} #${id}`
                  const Icon = line ? Route : Medal

                  return (
                    <li
                      key={`${item.type}-${id}`}
                      className="flex min-w-0 items-center gap-1 py-1.5 max-lg:pr-5"
                    >
                      <span className="w-4 shrink-0 text-xs text-muted-foreground tabular-nums">
                        {index + 1}
                      </span>
                      <div className="min-w-0 flex-1">
                        <span className="block text-sm font-medium wrap-anywhere">
                          {name}
                        </span>
                        <span className="flex items-center gap-1 text-xs text-muted-foreground">
                          <Icon className="size-3" aria-hidden="true" />
                          {line && id === profile.mainLineId
                            ? "Line · shown in headline"
                            : item.type}
                          {choice &&
                            "hidden" in choice &&
                            choice.hidden &&
                            " · hidden until earned"}
                        </span>
                      </div>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        className="size-10 lg:size-7"
                        aria-label={`Move ${name} up`}
                        disabled={index === 0}
                        onClick={() => move(index, index - 1)}
                      >
                        <ArrowUp />
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        className="size-10 lg:size-7"
                        aria-label={`Move ${name} down`}
                        disabled={index === draft.length - 1}
                        onClick={() => move(index, index + 1)}
                      >
                        <ArrowDown />
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        className="hover:text-destructive lg:size-7"
                        aria-label={`Remove ${name}`}
                        onClick={() =>
                          change((items) => items.filter((_, i) => i !== index))
                        }
                      >
                        <X />
                      </Button>
                    </li>
                  )
                })}
              </ol>
            )}
            <div className="flex flex-wrap gap-2 [&>button]:w-auto">
              <ChoicePicker
                label="Add line"
                searchLabel="Find a line"
                choices={availableLines}
                onChoose={(lineId) =>
                  change((items) => [...items, { type: "Line", lineId }])
                }
              />
              <ChoicePicker
                label="Add achievement"
                searchLabel="Find an achievement"
                choices={availableAchievements}
                onChoose={(achievementId) =>
                  change((items) => [
                    ...items,
                    { type: "Achievement", achievementId },
                  ])
                }
              />
            </div>
          </section>
        </fieldset>
      </div>
      <InspectorActions
        error={error}
        warning={
          changedRemotely
            ? "The profile items changed while you were editing. Discard your edits and reopen to see the latest order."
            : undefined
        }
        creating={false}
        dirty={dirty}
        busy={busy}
        saveDisabled={changedRemotely}
        onDiscard={onDiscard}
      />
    </form>
  )
}
