import { Check, EyeOff, Flag, MapPinOff, Route } from "lucide-react"
import { useEffect, useRef } from "react"
import { isDefined } from "remeda"
import type {
  CatalogKind,
  LineId,
} from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbenchModel"
import { Button } from "@/components/ui/button"
import { cn } from "@/lib/utils"

export interface CatalogItem {
  id: number
  name: string
  detail: string
  color?: string
  hidden?: boolean
  excluded?: boolean
}

interface Props {
  items: readonly CatalogItem[]
  catalog: CatalogKind
  lineId?: LineId
  mainLineId: number | null
  picked?: ReadonlySet<number>
  selectedId?: number
  excludedId?: number
  busy: boolean
  onSelect: (id: number) => void
  emptyLabel: string
}

export function CatalogResults({
  items,
  catalog,
  lineId,
  mainLineId,
  picked,
  selectedId,
  excludedId,
  busy,
  onSelect,
  emptyLabel,
}: Props) {
  const list = useRef<HTMLUListElement>(null)
  useEffect(() => {
    const results = list.current
    const selected = results?.querySelector("button[aria-pressed=true]")

    if (!results || !selected || picked || !isDefined(selectedId)) {
      return
    }

    const row = selected.getBoundingClientRect()
    const bounds = results.getBoundingClientRect()
    results.scrollTop +=
      Math.min(0, row.top - bounds.top) +
      Math.max(0, row.bottom - bounds.bottom)
  }, [catalog, picked, selectedId, lineId])

  return (
    <ul
      ref={list}
      className="min-h-14 flex-1 space-y-0.5 overflow-y-auto overscroll-contain p-1"
      aria-label={
        catalog === "achievement" ? "Achievements" : "Achievement lines"
      }
    >
      {items.map((item) => {
        const isSelected = picked?.has(item.id) ?? selectedId === item.id

        return (
          <li key={item.id}>
            <Button
              type="button"
              variant="ghost"
              className={cn(
                "h-auto w-full min-w-0 justify-start border border-transparent px-2 py-1.5 text-left font-normal focus-visible:ring-inset has-[>svg]:px-2 max-lg:min-h-11",
                isSelected && "border-primary/30 bg-primary/10",
              )}
              aria-pressed={isSelected}
              disabled={busy || item.id === excludedId}
              title={item.name}
              onClick={() => onSelect(item.id)}
            >
              {item.color ? (
                <span
                  className="size-2 shrink-0 rounded-full"
                  style={{ backgroundColor: item.color }}
                />
              ) : (
                <Route className="size-3.5 shrink-0 text-muted-foreground" />
              )}
              <span className="min-w-0 flex-1">
                <span className="block truncate text-xs font-medium">
                  {item.name}
                </span>
                <span className="mt-0.5 block truncate text-[11px] text-muted-foreground">
                  {item.detail}
                </span>
              </span>
              {picked && isSelected && (
                <Check
                  className="size-4 shrink-0 text-primary"
                  aria-hidden="true"
                />
              )}
              {item.hidden && (
                <span title="Hidden until earned">
                  <EyeOff
                    className="size-3.5 shrink-0 text-muted-foreground"
                    aria-label="Hidden until earned"
                  />
                </span>
              )}
              {item.excluded && (
                <span title="Hidden on ranked maps">
                  <MapPinOff
                    className="size-3.5 shrink-0 text-muted-foreground"
                    aria-label="Hidden on ranked maps"
                  />
                </span>
              )}
              {catalog === "line" && item.id === mainLineId && (
                <span title="Main line">
                  <Flag
                    className="size-3.5 shrink-0 text-primary"
                    aria-label="Main line"
                  />
                </span>
              )}
            </Button>
          </li>
        )
      })}
      {!items.length && (
        <li className="p-3 text-center text-xs text-muted-foreground">
          {emptyLabel}
        </li>
      )}
    </ul>
  )
}
