import { useId, useImperativeHandle, type Ref } from "react"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { FieldDescription } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import {
  AchievementPicker,
  choicesById,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import { OrderedItemActions } from "@/features/achievement-editor/components/OrderedItemActions"

export interface LineInspectorHandle {
  addCheckpoint: (id: number) => void
}

export interface CheckpointControls {
  ref?: Ref<LineInspectorHandle>
  checkpointSectionRef: Ref<HTMLElement>
  choices: Choice[]
  onSelectAchievement: (id: number) => void
}

interface Props extends CheckpointControls {
  ids: number[]
  busy: boolean
  picking: boolean
  onPick: (request: GraphPick | null) => void
  onChange: (update: (ids: number[]) => number[]) => void
}

export function LineCheckpoints({
  ref,
  checkpointSectionRef,
  choices,
  onSelectAchievement,
  ids,
  busy,
  picking,
  onPick,
  onChange,
}: Props) {
  const heading = useId()

  const total = ids.length
  const selected = new Set(ids)
  const available = choices.filter((choice) => !selected.has(choice.id))
  const checkpoints = choicesById(choices)
  const firstCheckpointHint = choices.length
    ? "Choose an achievement to start this line."
    : "Create an achievement to add the first checkpoint."

  const addCheckpoint = (id: number) => {
    onChange((current) => (current.includes(id) ? current : [...current, id]))
  }

  useImperativeHandle(ref, () => ({ addCheckpoint }))

  const removeCheckpoint = (id: number) => {
    onPick(null)
    onChange((current) => current.filter((candidate) => candidate !== id))
  }

  const moveCheckpoint = (id: number, target: (index: number) => number) => {
    onPick(null)
    onChange((current) => {
      const from = current.indexOf(id)
      const to = target(from)

      if (from < 0 || to < 0 || to >= current.length || from === to) {
        return current
      }

      const ordered = [...current]
      ordered.splice(from, 1)
      ordered.splice(to, 0, id)

      return ordered
    })
  }

  return (
    <section
      ref={checkpointSectionRef}
      aria-labelledby={heading}
      tabIndex={-1}
      className="@container grid grid-cols-1 gap-3"
    >
      <h3
        id={heading}
        className="flex items-center gap-2 text-sm font-semibold"
      >
        Checkpoints
        <Badge variant="secondary" className="tabular-nums">
          {total}
        </Badge>
      </h3>
      {!total && (
        <FieldDescription className="text-xs">
          {firstCheckpointHint}
        </FieldDescription>
      )}
      {total > 1 && (
        <FieldDescription className="text-xs">
          Reorder with the arrows or edit a position.
        </FieldDescription>
      )}
      <ol
        hidden={!total}
        className="min-w-0 divide-y"
        aria-label="Ordered checkpoints"
      >
        {ids.map((id, index) => {
          const name = checkpoints.get(id)?.name ?? `Achievement #${id}`

          return (
            <li
              key={id}
              tabIndex={-1}
              data-checkpoint-id={id}
              className="flex min-w-0 items-center gap-1 py-1.5 first:pt-0 last:pb-0 @max-[15rem]:gap-0"
            >
              <CheckpointPosition
                key={index}
                name={name}
                position={index + 1}
                total={total}
                busy={busy}
                onMove={(position) => moveCheckpoint(id, () => position - 1)}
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
              <OrderedItemActions
                name={name}
                index={index}
                total={total}
                onMove={(offset) =>
                  moveCheckpoint(id, (position) => position + offset)
                }
                onRemove={() => removeCheckpoint(id)}
              />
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
            addCheckpoint(id)
          }}
          onPickFromGraph={() =>
            onPick({
              kind: "checkpoint",
              ids,
              onChange: (achievementIds) => onChange(() => achievementIds),
            })
          }
        />
      )}
      {!available.length && total > 0 && (
        <FieldDescription className="text-xs">
          All achievements are on this line.
        </FieldDescription>
      )}
    </section>
  )
}

function CheckpointPosition({
  name,
  position,
  total,
  busy,
  onMove,
}: {
  name: string
  position: number
  total: number
  busy: boolean
  onMove: (position: number) => void
}) {
  return (
    <Input
      type="text"
      inputMode="numeric"
      aria-label={`Position of ${name}`}
      title={`Move to position 1–${total}`}
      defaultValue={position}
      className="h-7 w-8 shrink-0 px-0 text-center font-mono text-muted-foreground hover:bg-accent max-lg:size-10 lg:text-xs @max-[15rem]:w-9"
      onFocus={(event) => event.currentTarget.select()}
      onBlur={({ currentTarget }) => {
        const next = Number(currentTarget.value)

        if (!Number.isInteger(next) || next < 1 || next > total || busy) {
          currentTarget.value = String(position)

          return
        }

        currentTarget.value = String(next)

        if (next !== position) {
          onMove(next)
        }
      }}
      onKeyDown={(event) => {
        if (event.key !== "Enter" && event.key !== "Escape") {
          return
        }

        event.preventDefault()

        if (event.key === "Escape") {
          event.currentTarget.value = String(position)
        }

        event.currentTarget.blur()
      }}
    />
  )
}
