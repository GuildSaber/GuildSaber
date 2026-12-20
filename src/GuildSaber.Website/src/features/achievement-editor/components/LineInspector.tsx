import { ArrowDown, ArrowUp, Flag, Route, X } from "lucide-react"
import {
  useEffect,
  useId,
  useImperativeHandle,
  useMemo,
  useState,
  type Ref,
  type SubmitEvent,
} from "react"
import type {
  AchievementLineDefinition,
  AchievementLineDefinitionResponse,
} from "@/client"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import { Input } from "@/components/ui/input"
import { AchievementCover } from "@/features/achievement-editor/components/AchievementCover"
import {
  AchievementPicker,
  InspectorActions,
  InspectorHeader,
  InspectorField,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import {
  useInspectorDraft,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"

const LINE_NAME_MAX_LENGTH = 64

export interface LineInspectorHandle {
  addCheckpoint: (id: number) => void
}

interface Props {
  ref?: Ref<LineInspectorHandle>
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
  onDiscard: () => void
  initialDraft?: InspectorDraft<AchievementLineDefinition>
  onDraftChange: (
    draft: InspectorDraft<AchievementLineDefinition> | null,
  ) => void
  onSave: (body: AchievementLineDefinition) => Promise<void>
  coverRevision?: number
  onCoverUploaded: (id: number, revision: number) => void
  onDelete?: () => Promise<void>
  onToggleMain?: () => Promise<void>
  onSelectAchievement: (id: number) => void
}

export const LineInspector = ({
  ref,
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
  onDiscard,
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
  const { draft, baseline, dirty, changedRemotely, setDraft } =
    useInspectorDraft(incoming, {
      initialDraft,
      picking: Boolean(pick),
      onDraftChange,
    })
  const [error, setError] = useState<string | null>(null)
  const checkpointsHeading = useId()
  const creating = !line
  const available = choices.filter(
    (choice) => !draft.achievementIds.includes(choice.id),
  )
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
    setDraft((previous) => ({
      ...previous,
      achievementIds: update(previous.achievementIds),
    }))
    setError(null)
  }

  const chooseCheckpoint = (id: number) => {
    updateCheckpoints((ids) => (ids.includes(id) ? ids : [...ids, id]))
  }

  useImperativeHandle(ref, () => ({ addCheckpoint: chooseCheckpoint }))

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
      setError(
        `The line name must be at most ${LINE_NAME_MAX_LENGTH} characters.`,
      )

      return
    }

    setError(null)

    try {
      await onSave({ name, achievementIds: draft.achievementIds })
    } catch (requestError) {
      setError(
        requestError instanceof Error
          ? requestError.message
          : "The achievement line could not be saved.",
      )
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
      <InspectorHeader
        title={draft.name.trim() || "New line"}
        icon={<Route className="size-5" />}
        dirty={dirty}
        busy={busy}
        onClose={onClose}
      >
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="lg:hidden"
          disabled={busy}
          onClick={onViewLine}
        >
          Preview
        </Button>
      </InspectorHeader>
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        <fieldset disabled={busy} className="min-w-0 space-y-4 p-4">
          <InspectorField label="Name">
            {(field) => (
              <Input
                {...field}
                required
                data-new-name={creating || undefined}
                maxLength={LINE_NAME_MAX_LENGTH}
                value={draft.name}
                onChange={(event) => changeName(event.target.value)}
              />
            )}
          </InspectorField>
          <section
            ref={checkpointSectionRef}
            aria-labelledby={checkpointsHeading}
            tabIndex={-1}
            className="@container grid grid-cols-1 gap-2 border-t pt-3"
          >
            <h3 id={checkpointsHeading} className="text-sm font-semibold">
              Checkpoints{" "}
              <span className="ml-1 text-xs font-normal text-muted-foreground tabular-nums">
                {draft.achievementIds.length}
              </span>
            </h3>
            {empty && (
              <p className="text-xs text-muted-foreground">
                {firstCheckpointHint}
              </p>
            )}
            {draft.achievementIds.length > 1 && (
              <p className="text-xs text-muted-foreground">
                Reorder with the arrows or edit a position.
              </p>
            )}
            <ol
              hidden={empty}
              className="min-w-0 space-y-1.5"
              aria-label="Ordered checkpoints"
            >
              {draft.achievementIds.map((id, index) => {
                const choice = choicesById.get(id)
                const name = choice?.name ?? `Achievement #${id}`

                return (
                  <li
                    key={id}
                    tabIndex={-1}
                    data-checkpoint-id={id}
                    className="flex min-w-0 items-center gap-1 border-b pb-1.5 last:border-0 last:pb-0 @max-[15rem]:gap-0"
                  >
                    <Input
                      key={index}
                      type="text"
                      inputMode="numeric"
                      aria-label={`Position of ${name}`}
                      title={`Move to position 1–${draft.achievementIds.length}`}
                      defaultValue={index + 1}
                      className="h-7 w-8 shrink-0 px-0 text-center font-mono text-muted-foreground hover:bg-accent max-lg:size-10 lg:text-xs @max-[15rem]:w-9"
                      onFocus={(event) => event.currentTarget.select()}
                      onBlur={({ currentTarget }) => {
                        const position = Number(currentTarget.value)
                        const next =
                          Number.isInteger(position) &&
                          position >= 1 &&
                          position <= draft.achievementIds.length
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
                    <Button
                      type="button"
                      variant="ghost"
                      onClick={() => onSelectAchievement(id)}
                      className="h-auto min-w-0 flex-1 justify-start px-1 py-1 text-left text-xs font-normal whitespace-normal hover:text-primary"
                      title={name}
                    >
                      <span className="line-clamp-2 min-w-0 wrap-anywhere">
                        {name}
                      </span>
                    </Button>
                    <ButtonGroup
                      className="shrink-0"
                      aria-label={`Reorder ${name}`}
                    >
                      <Button
                        type="button"
                        size="icon-sm"
                        variant="ghost"
                        className="size-10 lg:size-7 @max-[15rem]:w-9"
                        aria-label={`Move ${name} up`}
                        disabled={index === 0}
                        onClick={() =>
                          moveCheckpoint(id, (position) => position - 1)
                        }
                      >
                        <ArrowUp className="size-3.5" />
                      </Button>
                      <Button
                        type="button"
                        size="icon-sm"
                        variant="ghost"
                        className="size-10 lg:size-7 @max-[15rem]:w-9"
                        aria-label={`Move ${name} down`}
                        disabled={index === draft.achievementIds.length - 1}
                        onClick={() =>
                          moveCheckpoint(id, (position) => position + 1)
                        }
                      >
                        <ArrowDown className="size-3.5" />
                      </Button>
                    </ButtonGroup>
                    <Button
                      type="button"
                      size="icon-sm"
                      variant="ghost"
                      className="size-10 text-muted-foreground hover:text-destructive lg:size-7 @max-[15rem]:w-9"
                      aria-label={`Remove ${name}`}
                      onClick={() => {
                        onPick(null)
                        updateCheckpoints((ids) =>
                          ids.filter((candidate) => candidate !== id),
                        )
                      }}
                    >
                      <X className="size-3.5" />
                    </Button>
                  </li>
                )
              })}
            </ol>
            {!picking && choices.length > 0 && (
              <AchievementPicker
                label="Add checkpoint"
                searchLabel="Find a checkpoint"
                choices={available}
                onChoose={(id) => {
                  onPick(null)
                  chooseCheckpoint(id)
                }}
                onPickFromGraph={() =>
                  onPick({
                    kind: "checkpoint",
                    ids: draft.achievementIds,
                    onChange: (achievementIds) =>
                      updateCheckpoints(() => achievementIds),
                  })
                }
              />
            )}
            {!available.length && !empty && (
              <p className="text-xs text-muted-foreground">
                All achievements are on this line.
              </p>
            )}
          </section>
          {onToggleMain && (
            <section className="grid gap-2 border-t pt-3">
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="w-full"
                onClick={() =>
                  void run(onToggleMain, "The main line could not be changed.")
                }
              >
                <Flag
                  className={
                    isMain
                      ? "fill-current text-primary"
                      : "text-muted-foreground"
                  }
                />
                {isMain ? "Unset main line" : "Set as main line"}
              </Button>
              <p className="text-xs leading-relaxed text-muted-foreground">
                Changes the headline on player cards immediately.
              </p>
            </section>
          )}
          {line && (
            <AchievementCover
              kind="line"
              contextId={contextId}
              id={line.id}
              coverRevision={coverRevision}
              onUploaded={onCoverUploaded}
            />
          )}
        </fieldset>
      </div>
      <InspectorActions
        error={error}
        warning={
          changedRemotely
            ? "The saved line changed while you were editing. Saving will overwrite those changes."
            : undefined
        }
        deleteName="achievement line"
        creating={creating}
        dirty={dirty}
        busy={busy}
        onDelete={
          onDelete
            ? () =>
                void run(onDelete, "The achievement line could not be deleted.")
            : undefined
        }
        onDiscard={onDiscard}
      />
    </form>
  )
}
