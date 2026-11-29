import type { AchievementLineDefinitionResponse, Defaults, Item, Selection } from "@/client"
import { Button } from "@/components/ui/button"
import {
  ChoicePicker,
  InspectorActions,
  InspectorFeedback,
  type Choice,
} from "@/features/achievement-editor/components/InspectorControls"
import { useInspectorDraft, type InspectorDraft } from "@/features/achievement-editor/hooks/useInspectorDraft"
import { byName } from "@/features/achievement-editor/utils"
import { ArrowDown, ArrowUp, Contact, Flag, Medal, Route, X } from "lucide-react"
import { useState, type SubmitEvent } from "react"
import { toast } from "sonner"

interface Props {
  profile: Defaults
  lines: AchievementLineDefinitionResponse[]
  achievements: Array<Choice & { hidden: boolean }>
  busy: boolean
  initialDraft?: InspectorDraft<Item[]>
  onDraftChange: (draft: InspectorDraft<Item[]> | null) => void
  onClose: () => void
  onSave: (items: Item[]) => Promise<Selection>
}

export const ProfileInspector = ({
  profile,
  lines,
  achievements,
  busy,
  initialDraft,
  onDraftChange,
  onClose,
  onSave,
}: Props) => {
  const { draft, dirty, changedRemotely, setDraft, resetDraft } = useInspectorDraft(profile.items, {
    initialDraft,
    picking: false,
    onDraftChange,
  })
  const [error, setError] = useState<string | null>(null)
  const main = lines.find((line) => line.id === profile.mainLineId)
  const selectedLines = new Set(draft.flatMap((item) => (item.type === "Line" ? [item.lineId] : [])))
  const selectedAchievements = new Set(
    draft.flatMap((item) => (item.type === "Achievement" ? [item.achievementId] : [])),
  )
  const availableLines = lines
    .filter((line) => !selectedLines.has(line.id))
    .sort(byName)
    .map((line) => ({ id: line.id, name: line.name, detail: line.id === profile.mainLineId ? "Main line" : undefined }))
  const availableAchievements = achievements.filter((achievement) => !selectedAchievements.has(achievement.id))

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

    try {
      const saved = await onSave(draft)
      resetDraft(saved.items)
      setError(null)
      toast.success("Profile defaults saved", { position: "top-center" })
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : "The profile defaults could not be saved.")
    }
  }

  return (
    <form onSubmit={submit} className="flex min-h-0 flex-1 flex-col">
      <header className="flex items-center gap-2 border-b px-4 py-2 lg:py-4">
        <Contact className="text-primary size-4" aria-hidden="true" />
        <h2 className="flex-1 text-sm font-semibold">Profile defaults</h2>
        {dirty && <span className="text-xs text-amber-600 dark:text-amber-400">Unsaved</span>}
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          aria-label="Close inspector"
          disabled={busy}
          onClick={onClose}
        >
          <X />
        </Button>
      </header>
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        <fieldset disabled={busy} className="grid gap-4 p-4">
          <p className="text-muted-foreground text-xs leading-relaxed">
            Members who use this context’s defaults see these items in order on their <strong>/me</strong> card.
          </p>
          <div className="flex items-center gap-2 border-b pb-3 text-xs">
            <Flag className="text-muted-foreground size-4 shrink-0" aria-hidden="true" />
            <span className="text-muted-foreground">Main line</span>
            <span className="ml-auto text-right font-medium wrap-anywhere">{main?.name ?? "None selected"}</span>
          </div>
          <section aria-label="Profile items" className="grid min-w-0 gap-2">
            <h3 className="text-xs font-semibold">{main ? "Below the headline" : "Profile items"}</h3>
            {draft.length === 0 ? (
              <p className="text-muted-foreground text-xs leading-relaxed">
                No profile items. Add a line to show a member’s current checkpoint, or an achievement to show its
                progress.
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
                    <li key={`${item.type}-${id}`} className="flex min-w-0 items-center gap-1 py-1.5 max-lg:pr-5">
                      <span className="text-muted-foreground w-4 shrink-0 text-xs tabular-nums">{index + 1}</span>
                      <div className="min-w-0 flex-1">
                        <span className="block text-sm font-medium wrap-anywhere">{name}</span>
                        <span className="text-muted-foreground flex items-center gap-1 text-xs">
                          <Icon className="size-3" aria-hidden="true" />
                          {line && id === profile.mainLineId ? "Line · shown in headline" : item.type}
                          {choice && "hidden" in choice && choice.hidden && " · hidden until earned"}
                        </span>
                      </div>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon-sm"
                        className="lg:size-7"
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
                        className="lg:size-7"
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
                        onClick={() => change((items) => items.filter((_, i) => i !== index))}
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
                onChoose={(lineId) => change((items) => [...items, { type: "Line", lineId }])}
              />
              <ChoicePicker
                label="Add achievement"
                searchLabel="Find an achievement"
                choices={availableAchievements}
                onChoose={(achievementId) => change((items) => [...items, { type: "Achievement", achievementId }])}
              />
            </div>
          </section>
        </fieldset>
      </div>
      {changedRemotely && !busy && (
        <p role="status" className="px-3 pb-2 text-xs text-amber-600 dark:text-amber-400">
          The profile items changed while you were editing. Reset to load the latest order.
        </p>
      )}
      {error && (
        <div className="px-3 pb-2">
          <InspectorFeedback error={error} />
        </div>
      )}
      <InspectorActions
        creating={false}
        dirty={dirty}
        busy={busy}
        saveDisabled={changedRemotely}
        onReset={() => {
          resetDraft()
          setError(null)
        }}
      />
    </form>
  )
}
