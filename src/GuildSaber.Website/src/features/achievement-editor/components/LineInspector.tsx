import type { AchievementLineDefinition, AchievementLineDefinitionResponse } from "@/client"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { AchievementCover } from "@/features/achievement-editor/components/AchievementCover"
import {
  ChoicePicker,
  InspectorActions,
  InspectorFeedback,
  InspectorField,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import { useInspectorDraft, type InspectorDraft } from "@/features/achievement-editor/hooks/useInspectorDraft"
import { ArrowDown, ArrowUp, Crosshair, Flag, Route, X } from "lucide-react"
import { useEffect, useId, useMemo, useState, type Ref, type SubmitEvent } from "react"

const LINE_NAME_MAX_LENGTH = 64

interface Props {
  line?: AchievementLineDefinitionResponse
  contextId: number
  isMain: boolean
  choices: Choice[]
  checkpointSectionRef: Ref<HTMLElement>
  busy: boolean
  pick: GraphPick | null
  onPick: (request: GraphPick | null) => void
  onPreview: (line: AchievementLineDefinition | null) => void
  onViewLine: () => void
  onClose: () => void
  initialDraft?: InspectorDraft<AchievementLineDefinition>
  onDraftChange: (draft: InspectorDraft<AchievementLineDefinition> | null) => void
  onSave: (body: AchievementLineDefinition) => Promise<AchievementLineDefinitionResponse>
  coverRevision?: number
  onCoverUploaded: (id: number, revision: number) => void
  onDelete?: () => Promise<void>
  onToggleMain?: () => Promise<void>
  onSelectAchievement: (id: number) => void
}

export const LineInspector = ({
  line,
  contextId,
  isMain,
  choices,
  checkpointSectionRef,
  busy,
  pick,
  onPick,
  onPreview,
  onViewLine,
  onClose,
  initialDraft,
  onDraftChange,
  onSave,
  coverRevision,
  onCoverUploaded,
  onDelete,
  onToggleMain,
  onSelectAchievement,
}: Props) => {
  const incoming = useMemo<AchievementLineDefinition>(
    () => ({
      name: line?.name ?? "",
      achievementIds: line?.achievementIds ?? [],
    }),
    [line],
  )
  const { draft, baseline, dirty, changedRemotely, setDraft, resetDraft } = useInspectorDraft(incoming, {
    initialDraft,
    picking: Boolean(pick),
    onDraftChange,
  })
  const [error, setError] = useState<string | null>(null)
  const checkpointsHeading = useId()
  const creating = !line
  const available = choices.filter((choice) => !draft.achievementIds.includes(choice.id))
  const choicesById = new Map(choices.map((choice) => [choice.id, choice]))
  const empty = draft.achievementIds.length === 0
  const firstCheckpointHint = choices.length
    ? "Choose an achievement to start this line."
    : "Create an achievement to add the first checkpoint."
  const picking = pick?.kind === "checkpoint"

  useEffect(() => {
    onPreview(creating || dirty ? draft : null)
  }, [creating, dirty, draft, onPreview])

  const changeName = (name: string) => {
    setDraft((previous) => ({ ...previous, name }))
    setError(null)
    onPick(null)
  }

  const updateCheckpoints = (update: (ids: number[]) => number[]) => {
    setDraft((previous) => ({ ...previous, achievementIds: update(previous.achievementIds) }))
    setError(null)
  }

  const chooseCheckpoint = (id: number) => {
    updateCheckpoints((ids) => (ids.includes(id) ? ids : [...ids, id]))
  }

  const moveCheckpoint = (id: number, target: (index: number) => number) => {
    onPick(null)
    updateCheckpoints((ids) => {
      const from = ids.indexOf(id)
      const to = target(from)

      if (from < 0 || to < 0 || to >= ids.length || from === to) {
        return ids
      }

      const ordered = [...ids]
      ordered.splice(from, 1)
      ordered.splice(to, 0, id)

      return ordered
    })
  }

  const submit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    if (busy || (!creating && !dirty)) {
      return
    }

    const trimmedName = draft.name.trim()
    const name = draft.name === baseline.name ? draft.name : trimmedName

    if (!trimmedName) {
      setError("Enter a name for the achievement line.")

      return
    }

    if (name.length > LINE_NAME_MAX_LENGTH) {
      setError(`The line name must be at most ${LINE_NAME_MAX_LENGTH} characters.`)

      return
    }

    setError(null)

    try {
      const saved = await onSave({ name, achievementIds: draft.achievementIds })
      resetDraft({ name: saved.name, achievementIds: saved.achievementIds })
      onPick(null)
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : "The achievement line could not be saved.")
    }
  }

  const run = async (action: () => Promise<void>, message: string) => {
    setError(null)

    try {
      await action()
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : message)
    }
  }

  return (
    <form onSubmit={submit} noValidate className="flex min-h-0 flex-1 flex-col">
      <header className="flex items-center gap-3 border-b px-4 py-2 lg:py-4">
        <div className="text-primary hidden size-9 shrink-0 items-center justify-center rounded-lg border sm:flex">
          <Route className="size-5" aria-hidden />
        </div>
        <div className="min-w-0 flex-1">
          <h2 className="truncate text-sm font-semibold" title={draft.name}>
            {draft.name.trim() || "New achievement line"}
          </h2>
        </div>
        {dirty && <span className="text-xs text-amber-600 dark:text-amber-400">Unsaved</span>}
        <Button type="button" variant="outline" size="sm" className="lg:hidden" disabled={busy} onClick={onViewLine}>
          View line
        </Button>
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          className="max-lg:size-10"
          aria-label="Close inspector"
          disabled={busy}
          onClick={onClose}
        >
          <X className="size-4" />
        </Button>
      </header>
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        <fieldset disabled={busy} className="space-y-4 p-4">
          <InspectorField label="Name">
            {(field) => (
              <Input
                {...field}
                required
                maxLength={LINE_NAME_MAX_LENGTH}
                value={draft.name}
                onChange={(event) => changeName(event.target.value)}
              />
            )}
          </InspectorField>
          {line ? (
            <AchievementCover
              kind="line"
              contextId={contextId}
              id={line.id}
              coverRevision={coverRevision}
              onUploaded={onCoverUploaded}
            />
          ) : (
            <p className="text-muted-foreground text-xs">Save the line to add a cover image.</p>
          )}
          <section ref={checkpointSectionRef} aria-labelledby={checkpointsHeading} tabIndex={-1} className="grid gap-2">
            <h3 id={checkpointsHeading} className="text-xs font-semibold">
              Checkpoints
            </h3>
            <p className="text-muted-foreground text-xs leading-relaxed">
              {empty ? firstCheckpointHint : "Enter a position or use the arrows to change the display order."}
            </p>
            <ol hidden={empty} className="space-y-1.5" aria-label="Ordered checkpoints">
              {draft.achievementIds.map((id, index) => {
                const choice = choicesById.get(id)
                const name = choice?.name ?? `Achievement #${id}`

                return (
                  <li key={id} className="bg-muted/45 flex min-w-0 items-center gap-1 rounded-md border p-1">
                    <input
                      key={index}
                      type="text"
                      inputMode="numeric"
                      aria-label={`Position of ${name}`}
                      title={`Move to position 1–${draft.achievementIds.length}`}
                      defaultValue={index + 1}
                      className="text-muted-foreground hover:bg-accent focus-visible:ring-ring h-7 w-8 shrink-0 rounded text-center font-mono text-xs focus-visible:ring-2 max-lg:size-10"
                      onFocus={(event) => event.currentTarget.select()}
                      onBlur={({ currentTarget }) => {
                        const position = Number(currentTarget.value)
                        const next =
                          Number.isInteger(position) && position >= 1 && position <= draft.achievementIds.length
                            ? position
                            : index + 1
                        currentTarget.value = String(next)

                        if (next !== index + 1 && !busy) {
                          moveCheckpoint(id, () => next - 1)
                        }
                      }}
                      onKeyDown={(event) => {
                        if (event.key !== "Enter" && event.key !== "Escape") {
                          return
                        }

                        event.preventDefault()

                        if (event.key === "Escape") {
                          event.currentTarget.value = String(index + 1)
                        }

                        event.currentTarget.blur()
                      }}
                    />
                    <button
                      type="button"
                      onClick={() => onSelectAchievement(id)}
                      className="hover:text-primary min-w-0 flex-1 truncate py-1.5 text-left text-xs"
                      title={name}
                    >
                      {name}
                    </button>
                    <Button
                      type="button"
                      size="icon-sm"
                      variant="ghost"
                      className="size-10 lg:size-6"
                      aria-label={`Move ${name} up`}
                      disabled={index === 0}
                      onClick={() => moveCheckpoint(id, (position) => position - 1)}
                    >
                      <ArrowUp className="size-3.5" />
                    </Button>
                    <Button
                      type="button"
                      size="icon-sm"
                      variant="ghost"
                      className="size-10 lg:size-6"
                      aria-label={`Move ${name} down`}
                      disabled={index === draft.achievementIds.length - 1}
                      onClick={() => moveCheckpoint(id, (position) => position + 1)}
                    >
                      <ArrowDown className="size-3.5" />
                    </Button>
                    <Button
                      type="button"
                      size="icon-sm"
                      variant="ghost"
                      className="hover:text-destructive size-10 lg:size-6"
                      aria-label={`Remove ${name}`}
                      onClick={() => {
                        onPick(null)
                        updateCheckpoints((ids) => ids.filter((candidate) => candidate !== id))
                      }}
                    >
                      <X className="size-3.5" />
                    </Button>
                  </li>
                )
              })}
            </ol>
            {available.length > 0 ? (
              <ChoicePicker
                label={empty ? "Add first checkpoint" : "Add checkpoint"}
                searchLabel="Find a checkpoint"
                choices={available}
                onChoose={(id) => {
                  onPick(null)
                  chooseCheckpoint(id)
                }}
              />
            ) : (
              Boolean(choices.length) && (
                <p className="text-muted-foreground text-xs">All achievements in this context are on this line.</p>
              )
            )}
            {choices.length > 0 && (
              <Button
                type="button"
                size="sm"
                variant={picking ? "secondary" : "ghost"}
                className="w-full justify-start"
                aria-pressed={picking}
                onClick={() =>
                  onPick(
                    picking
                      ? null
                      : {
                          kind: "checkpoint",
                          ids: draft.achievementIds,
                          onChange: (achievementIds) => updateCheckpoints(() => achievementIds),
                        },
                  )
                }
              >
                <Crosshair className="size-3.5" />
                {picking ? "Done picking" : "Pick from graph"}
              </Button>
            )}
          </section>
          {onToggleMain && (
            <div className="bg-muted/45 grid gap-2 rounded-lg border p-3">
              <div className="flex items-center gap-2 text-xs font-medium">
                <Flag className={isMain ? "text-primary size-3.5" : "text-muted-foreground size-3.5"} />
                {isMain ? "Context main line" : "Main line"}
              </div>
              <p className="text-muted-foreground text-xs leading-relaxed">
                Player cards show overall progress along the main line for this context.
              </p>
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="w-full"
                onClick={() => void run(onToggleMain, "The main line could not be changed.")}
              >
                {isMain ? "Stop using as main line" : "Use as main line"}
              </Button>
            </div>
          )}
        </fieldset>
      </div>
      {changedRemotely && !busy && (
        <p role="status" className="px-3 pb-2 text-xs text-amber-600 dark:text-amber-400">
          The saved line changed while you were editing. Reset to load the latest version. Saving replaces it.
        </p>
      )}
      {error && (
        <div className="max-h-36 overflow-y-auto px-3 pb-2">
          <InspectorFeedback error={error} />
        </div>
      )}
      <InspectorActions
        deleteName="achievement line"
        creating={creating}
        dirty={dirty}
        busy={busy}
        onDelete={onDelete ? () => void run(onDelete, "The achievement line could not be deleted.") : undefined}
        onReset={() => {
          resetDraft()
          setError(null)
          onPick(null)
        }}
      />
    </form>
  )
}
