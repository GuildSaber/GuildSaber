import { GripVertical, X } from "lucide-react"
import { type KeyboardEvent, type Ref, useId } from "react"
import type { profileItems } from "@/features/players/utils/profileItems"
import { Button } from "@/components/ui/button"
import { LineEmblem } from "@/features/achievement-editor/components/AchievementEmblem"
import { getEditorCoverUrl } from "@/features/achievement-editor/utils/achievementDisplay"
import { ProfileItemType } from "@/features/achievement-editor/utils/achievementTypes"
import { MapAchievementsIcon } from "@/features/maps/components/MapAchievements/MapAchievementsIcon"

type Pin = ReturnType<typeof profileItems>["pinned"][number]

interface Props {
  ref: Ref<HTMLOListElement>
  pinned: readonly Pin[]
  onMove: (from: number, to: number) => void
  onRemove: (index: number) => void
}

export function ProfileOrder({ ref, pinned, onMove, onRemove }: Props) {
  const instructions = useId()

  const move = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const offsets: Record<string, number> = {
      ArrowLeft: -1,
      ArrowUp: -1,
      ArrowRight: 1,
      ArrowDown: 1,
    }
    const offset = offsets[event.key]

    if (!offset) {
      return
    }

    event.preventDefault()
    const target = index + offset

    if (target < 0 || target >= pinned.length) {
      return
    }

    const handle = event.currentTarget
    onMove(index, target)
    requestAnimationFrame(() => handle.focus())
  }

  return (
    <>
      <span id={instructions} className="sr-only">
        Drag or use the arrow keys to move this item one position.
      </span>
      {!pinned.length && (
        <p className="rounded-lg border border-dashed p-4 text-center text-sm text-muted-foreground">
          Nothing pinned. Add a line or achievement above.
        </p>
      )}
      <ol
        ref={ref}
        aria-label="Profile order"
        aria-live="polite"
        className="grid auto-rows-fr grid-cols-[repeat(auto-fit,minmax(min(100%,17rem),1fr))] gap-2 empty:hidden"
      >
        {pinned.map(({ key, id, type, name, detail, color }, index) => (
          <li
            key={key}
            className="flex min-w-0 items-center gap-2 rounded-lg border bg-background p-1.5 only:pl-3"
          >
            {pinned.length > 1 && (
              <Button
                type="button"
                variant="ghost"
                size="icon-sm"
                className="cursor-grab touch-none text-muted-foreground hover:text-foreground active:cursor-grabbing max-lg:h-11 max-lg:w-10"
                data-drag-handle
                aria-describedby={instructions}
                title={`Drag to reorder ${name}`}
                aria-label={`Reorder ${name}`}
                onKeyDown={(event) => move(event, index)}
              >
                <GripVertical className="size-5" />
              </Button>
            )}
            {type === ProfileItemType.Line && (
              <LineEmblem
                className="size-10 text-primary"
                coverUrl={getEditorCoverUrl("line", id)}
              />
            )}
            {color && <MapAchievementsIcon id={id} color={color} />}
            <div className="min-w-0 flex-1">
              <p
                className="line-clamp-2 text-sm font-semibold wrap-anywhere"
                title={name}
              >
                {name}
              </p>
              <p
                className="truncate text-xs text-muted-foreground"
                title={detail}
              >
                {detail}
              </p>
            </div>
            <Button
              type="button"
              variant="ghost"
              size="icon-sm"
              aria-label={`Remove ${name}`}
              className="text-muted-foreground hover:text-destructive max-lg:size-11"
              onClick={() => onRemove(index)}
            >
              <X />
            </Button>
          </li>
        ))}
      </ol>
    </>
  )
}
