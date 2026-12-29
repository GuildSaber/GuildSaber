import { Flag, Route } from "lucide-react"
import { useEffect, useMemo } from "react"
import type {
  AchievementLineDefinition,
  AchievementLineDefinitionResponse,
} from "@/client"
import type { GraphPick } from "@/features/achievement-editor/components/InspectorControls"
import { Button } from "@/components/ui/button"
import { FieldSet, FieldDescription } from "@/components/ui/field"
import { Separator } from "@/components/ui/separator"
import { AchievementCover } from "@/features/achievement-editor/components/AchievementCover"
import { InspectorInput } from "@/features/achievement-editor/components/InspectorFields"
import { InspectorForm } from "@/features/achievement-editor/components/InspectorForm"
import {
  LineCheckpoints,
  type CheckpointControls,
  type LineInspectorHandle,
} from "@/features/achievement-editor/components/LineInspector/LineCheckpoints"
import {
  useInspectorDraft,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"

const LINE_NAME_MAX_LENGTH = 64

export type { LineInspectorHandle }

interface Props extends CheckpointControls {
  line?: AchievementLineDefinitionResponse
  contextId: number
  isMain: boolean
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
}

export const LineInspector = ({
  line,
  contextId,
  isMain,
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
  ...checkpoints
}: Props) => {
  const incoming = useMemo<AchievementLineDefinition>(
    () => ({
      name: line?.name ?? "",
      achievementIds: line?.achievementIds ?? [],
    }),
    [line],
  )
  const {
    draft,
    baseline,
    dirty,
    changedRemotely,
    setDraft,
    error,
    setError,
    run,
  } = useInspectorDraft(incoming, {
    initialDraft,
    picking: Boolean(pick),
    onDraftChange,
  })

  const creating = !line
  const trimmedName = draft.name.trim()

  useEffect(() => {
    onPreview(creating || dirty ? draft : null)
  }, [creating, dirty, draft, onPreview])

  const changeName = (name: string) => {
    setDraft((previous) => ({ ...previous, name }))
    onPick(null)
  }

  const updateCheckpoints = (update: (ids: number[]) => number[]) => {
    setDraft((previous) => ({
      ...previous,
      achievementIds: update(previous.achievementIds),
    }))
  }

  const save = () => {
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

    void run(
      () => onSave({ name, achievementIds: draft.achievementIds }),
      "The achievement line could not be saved.",
    )
  }

  return (
    <InspectorForm
      title={trimmedName || "New line"}
      icon={<Route className="size-5" />}
      id={line?.id}
      dirty={dirty}
      busy={busy}
      creating={creating}
      error={error}
      warning={
        changedRemotely
          ? "The saved line changed while you were editing. Saving will overwrite those changes."
          : undefined
      }
      deleteName="achievement line"
      onClose={onClose}
      onSave={save}
      onDiscard={onDiscard}
      onDelete={
        onDelete
          ? () =>
              void run(onDelete, "The achievement line could not be deleted.")
          : undefined
      }
      headerAction={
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
      }
    >
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        <FieldSet disabled={busy} className="min-w-0 gap-4 p-4 max-lg:pr-8">
          <InspectorInput
            label="Name"
            required
            data-new-name={creating || undefined}
            maxLength={LINE_NAME_MAX_LENGTH}
            value={draft.name}
            onChange={changeName}
          />
          <Separator />
          <LineCheckpoints
            {...checkpoints}
            ids={draft.achievementIds}
            busy={busy}
            picking={pick?.kind === "checkpoint"}
            onPick={onPick}
            onChange={updateCheckpoints}
          />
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
              <FieldDescription className="text-xs">
                Changes the headline on player cards immediately.
              </FieldDescription>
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
        </FieldSet>
      </div>
    </InspectorForm>
  )
}
