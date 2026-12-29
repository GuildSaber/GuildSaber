import { Plus, Trash2 } from "lucide-react"
import type { GroupDraft } from "@/features/achievement-editor/utils/achievementDraft"
import { Button } from "@/components/ui/button"
import {
  Card,
  CardAction,
  CardHeader,
  CardTitle,
  CardDescription,
  CardContent,
} from "@/components/ui/card"
import { FieldDescription, FieldSet } from "@/components/ui/field"
import {
  AchievementPicker,
  SelectedChoices,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import { InspectorInput } from "@/features/achievement-editor/components/InspectorFields"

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
  <FieldSet disabled={busy} className="min-w-0 gap-3 p-4 max-lg:pr-8">
    {choices.length > 0 && (
      <FieldDescription className="text-xs">
        Players must meet the minimum in every group.
      </FieldDescription>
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
      <Plus className="size-3.5" />
      {groups.length ? "Add another group" : "Add prerequisite group"}
    </Button>
    {choices.length === 0 && (
      <FieldDescription className="text-xs">
        Create another achievement to add it as a prerequisite.
      </FieldDescription>
    )}
  </FieldSet>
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
    <Card className="min-w-0 gap-3 rounded-lg border bg-muted/50 py-3 shadow-none">
      <CardHeader className="items-center gap-1 px-3">
        <CardTitle className="text-sm">Group {number}</CardTitle>
        <CardDescription aria-live="polite" className="text-xs">
          {describeGroup(group)}
        </CardDescription>
        <CardAction>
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
        </CardAction>
      </CardHeader>
      <CardContent className="grid min-w-0 grid-cols-1 gap-3 px-3">
        <SelectedChoices
          choices={choices}
          ids={group.ids}
          onRemove={(id) => {
            onPick(null)
            changeIds(group.ids.filter((candidate) => candidate !== id))
          }}
        />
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
          <InspectorInput
            label={`Minimum earned in group ${number}`}
            type="number"
            min={1}
            max={Math.max(1, group.ids.length)}
            step={1}
            value={group.count}
            onChange={changeCount}
          />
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
      </CardContent>
    </Card>
  )
}
