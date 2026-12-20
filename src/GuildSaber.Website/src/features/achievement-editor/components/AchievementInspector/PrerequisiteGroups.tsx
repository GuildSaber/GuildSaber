import { Plus, Trash2 } from "lucide-react"
import type { GroupDraft } from "@/features/achievement-editor/utils/achievementDraft"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import {
  AchievementPicker,
  InspectorField,
  SelectedChoices,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"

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

  return minimum === ids.length
    ? `Require all ${ids.length}`
    : `Require any ${minimum} of ${ids.length}`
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

export const PrerequisiteGroups = ({
  groups,
  choices,
  busy,
  pick,
  onPick,
  onChange,
  onAdd,
}: Props) => (
  <fieldset disabled={busy} className="space-y-3 p-4">
    {choices.length > 0 && (
      <p className="text-xs leading-relaxed text-muted-foreground">
        Players must meet the minimum in every group.
      </p>
    )}
    {groups.map((group, index) => (
      <PrerequisiteGroup
        key={group.key}
        group={group}
        number={index + 1}
        choices={choices}
        picking={pick?.kind === "prerequisite" && pick.groupKey === group.key}
        onPick={onPick}
        onChange={(change) =>
          onChange((previous) =>
            previous.map((item) =>
              item.key === group.key ? change(item) : item,
            ),
          )
        }
        onRemove={() =>
          onChange((previous) =>
            previous.filter((item) => item.key !== group.key),
          )
        }
      />
    ))}
    <Button
      type="button"
      size="sm"
      variant="outline"
      className="w-full justify-start"
      disabled={choices.length === 0}
      onClick={onAdd}
    >
      <Plus className="size-3.5" />{" "}
      {groups.length ? "Add another group" : "Add prerequisite group"}
    </Button>
    {choices.length === 0 && (
      <p className="text-xs text-muted-foreground">
        Create another achievement to add it as a prerequisite.
      </p>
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

const PrerequisiteGroup = ({
  group,
  number,
  choices,
  picking,
  onPick,
  onChange,
  onRemove,
}: PrerequisiteGroupProps) => {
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

  return (
    <div className="grid min-w-0 grid-cols-1 gap-2 border-t pt-2">
      <div className="flex items-center justify-between gap-2">
        <h3 className="text-xs font-semibold">
          <span className="font-normal text-muted-foreground">
            Group {number} ·{" "}
          </span>
          <span aria-live="polite">{describeGroup(group)}</span>
        </h3>
        <Button
          type="button"
          size="icon-sm"
          variant="ghost"
          className="size-7 text-muted-foreground hover:text-destructive max-lg:size-10"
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
      {!picking && choices.length > 0 && (
        <AchievementPicker
          label="Add achievement"
          searchLabel={`Find prerequisite for group ${number}`}
          choices={available}
          onChoose={(id) => {
            onPick(null)
            changeIds([...group.ids, id])
          }}
          onPickFromGraph={() =>
            onPick({
              kind: "prerequisite",
              groupKey: group.key,
              ids: group.ids,
              onChange: changeIds,
            })
          }
        />
      )}
      {(group.ids.length > 1 || group.count !== "1") && (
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
              <span className="text-xs text-muted-foreground">
                of {group.ids.length} selected
              </span>
            </div>
          )}
        </InspectorField>
      )}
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
