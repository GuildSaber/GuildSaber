import type { ReactNode } from "react"
import { useDragAndDrop } from "@formkit/drag-and-drop/react"
import { RotateCcw, Save } from "lucide-react"
import { isDeepEqual, swapIndices } from "remeda"
import type { Item } from "@/client"
import { Button } from "@/components/ui/button"
import { ChoicePicker } from "@/features/achievement-editor/components/InspectorControls"
import { ProfileItemType } from "@/features/achievement-editor/utils/achievementTypes"
import { ProfileOrder } from "@/features/players/components/PlayerAchievements/ProfileOrder"
import { useProfileEditor } from "@/features/players/hooks/useProfileEditor"
import { profileItems } from "@/features/players/utils/profileItems"

interface Props {
  contextId: number
  playerId: number
  onDone: () => void
  pending: ReactNode
}

export default function ProfileEditor({
  contextId,
  playerId,
  onDone,
  pending,
}: Props) {
  const { profile, save } = useProfileEditor(contextId, playerId)

  if (profile.isPending) {
    return pending
  }

  if (!profile.data) {
    return (
      <div className="col-span-full flex flex-wrap items-center gap-2">
        <p role="alert" className="text-sm">
          Could not load your profile.
        </p>
        <Button
          type="button"
          variant="outline"
          onClick={() => void profile.refetch()}
        >
          Retry
        </Button>
        <Button type="button" variant="ghost" onClick={onDone}>
          Cancel
        </Button>
      </div>
    )
  }

  return <PinEditor data={profile.data} save={save} onDone={onDone} />
}

type ProfileState = ReturnType<typeof useProfileEditor>

function PinEditor({
  data,
  save,
  onDone,
}: {
  data: NonNullable<ProfileState["profile"]["data"]>
  save: ProfileState["save"]
  onDone: () => void
}) {
  const [list, items, setItems] = useDragAndDrop<HTMLOListElement, Item>(
    data.items,
    {
      dragHandle: "[data-drag-handle]:enabled",
      dropZoneClass: "opacity-40",
      synthDropZoneClass: "opacity-40",
      onSort: save.reset,
    },
  )

  const { pinned, lines, achievements } = profileItems(
    items,
    data.lines,
    data.achievements,
  )

  const canSave = !isDeepEqual(items, data.items)
  const canRestoreDefaults = !data.usesDefaults || canSave

  const change = (next: Item[]) => {
    save.reset()
    setItems(next)
  }

  const add = (item: Item) => change([...items, item])

  const submit = (selection: Item[] | null) =>
    save.mutate(selection, { onSuccess: onDone })

  return (
    <fieldset
      disabled={save.isPending}
      className="col-span-full min-w-0 space-y-3"
    >
      <legend className="sr-only">Edit pinned achievements</legend>
      <div className="flex flex-wrap gap-2 [&>button]:w-auto max-lg:[&>button]:h-11">
        <ChoicePicker
          label="Add line"
          searchLabel="Find a line"
          choices={lines}
          onChoose={(lineId) => add({ type: ProfileItemType.Line, lineId })}
        />
        <ChoicePicker
          label="Add achievement"
          searchLabel="Find an achievement"
          choices={achievements}
          onChoose={(achievementId) =>
            add({ type: ProfileItemType.Achievement, achievementId })
          }
        />
      </div>

      <ProfileOrder
        pinned={pinned}
        ref={list}
        onMove={(from, to) => change(swapIndices(items, from, to))}
        onRemove={(index) =>
          change(items.filter((_, position) => position !== index))
        }
      />

      {save.isError && (
        <p role="alert" className="text-sm text-destructive">
          {save.error.message}
        </p>
      )}
      <div className="flex flex-wrap items-center justify-end gap-2 max-lg:pr-3 max-lg:[&>button]:h-11">
        <Button
          type="button"
          variant="ghost"
          className="mr-auto max-sm:w-full"
          disabled={!canRestoreDefaults}
          onClick={() => submit(null)}
        >
          <RotateCcw /> Use context defaults
        </Button>
        <Button type="button" variant="outline" onClick={onDone}>
          Cancel
        </Button>
        <Button type="button" disabled={!canSave} onClick={() => submit(items)}>
          <Save /> Save changes
        </Button>
      </div>
    </fieldset>
  )
}
