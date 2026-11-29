import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import type { GroupDraft } from "@/features/achievement-editor/achievementDraft"
import {
  ChoicePicker,
  InspectorField,
  SelectedChoices,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import { Crosshair, Plus, Trash2 } from "lucide-react"

function describeGroup({ count, ids }: GroupDraft) {
  const minimum = Number(count)

  if (!ids.length) {
    return "Choose prerequisites"
  }

  if (!Number.isInteger(minimum) || minimum < 1 || minimum > ids.length) {
    return `Enter a minimum from 1 to ${ids.length}`
  }

  if (ids.length === 1) {
    return "Require this achievement"
  }

  return minimum === ids.length ? `Require all ${ids.length}` : `Require any ${minimum} of ${ids.length}`
}

interface Props {
  groups: GroupDraft[]
  choices: Choice[]
  busy: boolean
  pick: GraphPick | null
  onPick: (request: GraphPick | null) => void
  onChange: (update: (groups: GroupDraft[]) => GroupDraft[]) => void
  onAdd: () => void
}

export const PrerequisiteGroups = ({ groups, choices, busy, pick, onPick, onChange, onAdd }: Props) => (
  <fieldset disabled={busy} className="space-y-3 p-4">
    <p className="text-muted-foreground text-xs leading-relaxed">
      Players must satisfy every group. Set a minimum within each group to allow alternative paths.
    </p>
    {groups.map((group, index) => (
      <PrerequisiteGroup
        key={group.key}
        group={group}
        number={index + 1}
        choices={choices}
        picking={pick?.kind === "prerequisite" && pick.groupKey === group.key}
        onPick={onPick}
        onChange={(change) =>
          onChange((previous) => previous.map((item) => (item.key === group.key ? change(item) : item)))
        }
        onRemove={() => onChange((previous) => previous.filter((item) => item.key !== group.key))}
      />
    ))}
    {!groups.length && (
      <p className="text-muted-foreground rounded-md border border-dashed p-3 text-center text-xs">
        No prerequisite groups
      </p>
    )}
    <Button
      type="button"
      size="sm"
      variant="outline"
      className="w-full justify-start"
      disabled={choices.length === 0}
      onClick={onAdd}
    >
      <Plus className="size-3.5" /> Add prerequisite group
    </Button>
    {choices.length === 0 && (
      <p className="text-muted-foreground text-xs">Create another achievement to add it as a prerequisite.</p>
    )}
  </fieldset>
)

interface PrerequisiteGroupProps {
  group: GroupDraft
  number: number
  choices: Choice[]
  picking: boolean
  onPick: (request: GraphPick | null) => void
  onChange: (update: (group: GroupDraft) => GroupDraft) => void
  onRemove: () => void
}

const PrerequisiteGroup = ({ group, number, choices, picking, onPick, onChange, onRemove }: PrerequisiteGroupProps) => {
  const available = choices.filter((choice) => !group.ids.includes(choice.id))

  const changeIds = (ids: number[]) => {
    onChange((current) => {
      const count =
        ids.length < current.ids.length && Number(current.count) > ids.length
          ? String(Math.max(1, ids.length))
          : current.count

      return { ...current, ids, count }
    })
  }

  const changeCount = (count: string) => {
    onPick(null)
    onChange((current) => ({ ...current, count }))
  }

  const togglePicking = () => {
    onPick(
      picking
        ? null
        : {
            kind: "prerequisite",
            groupKey: group.key,
            ids: group.ids,
            onChange: changeIds,
          },
    )
  }

  return (
    <div className="bg-muted/45 grid gap-2 rounded-lg border p-2.5">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-xs font-semibold">
          <span className="text-muted-foreground font-normal">Group {number} · </span>
          <span aria-live="polite">{describeGroup(group)}</span>
        </h3>
        <Button
          type="button"
          size="icon-sm"
          variant="ghost"
          className="text-muted-foreground hover:text-destructive size-7"
          aria-label={`Remove group ${number}`}
          onClick={() => {
            onPick(null)
            onRemove()
          }}
        >
          <Trash2 className="size-3.5" />
        </Button>
      </div>
      {group.ids.length > 0 && (
        <div className="flex flex-wrap gap-1">
          <SelectedChoices
            choices={choices}
            ids={group.ids}
            onRemove={(id) => {
              onPick(null)
              changeIds(group.ids.filter((candidate) => candidate !== id))
            }}
          />
        </div>
      )}
      <ChoicePicker
        label="Add achievement"
        searchLabel={`Find prerequisite for group ${number}`}
        choices={available}
        onChoose={(id) => {
          onPick(null)
          changeIds([...group.ids, id])
        }}
      />
      <Button
        type="button"
        size="sm"
        variant={picking ? "secondary" : "ghost"}
        className="w-full justify-start"
        disabled={!choices.length}
        aria-pressed={picking}
        onClick={togglePicking}
      >
        <Crosshair className="size-3.5" />
        {picking ? "Done picking" : "Pick from graph"}
      </Button>
      <InspectorField label={`Minimum earned in group ${number}`}>
        {(field) => (
          <div className="flex items-center gap-2">
            <Input
              {...field}
              type="number"
              min={1}
              max={group.ids.length || 1}
              step={1}
              className="w-20"
              value={group.count}
              onChange={(event) => changeCount(event.target.value)}
            />
            <span className="text-muted-foreground text-xs">of {group.ids.length} selected</span>
          </div>
        )}
      </InspectorField>
      {group.ids.length > 1 && Number(group.count) !== group.ids.length && (
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="justify-self-start"
          onClick={() => changeCount(String(group.ids.length))}
        >
          Require all {group.ids.length}
        </Button>
      )}
    </div>
  )
}
