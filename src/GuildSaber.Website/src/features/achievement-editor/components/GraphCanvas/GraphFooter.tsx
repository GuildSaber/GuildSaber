import { Check, GitBranch, List, Pencil } from "lucide-react"
import { useMediaQuery } from "usehooks-ts"
import type { GraphPickKind } from "@/features/achievement-editor/components/GraphCanvas/GraphScene"
import { Button } from "@/components/ui/button"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import { cn } from "@/lib/utils"

interface GraphFooterProps {
  compact: boolean
  hasLines: boolean
  hasCheckpoints: boolean
  selectedId: number | null
  picking?: GraphPickKind
  pickedCount: number
  onFinishPicking: () => void
  onSelectAchievement: (id: number) => void
  onSelectPrerequisites?: (id: number) => void
}

export function GraphFooter({
  compact,
  hasLines,
  hasCheckpoints,
  selectedId,
  picking,
  pickedCount,
  onFinishPicking,
  onSelectAchievement,
  onSelectPrerequisites,
}: GraphFooterProps) {
  const isDesktop = useMediaQuery("(min-width: 64rem)")

  const pickLabel = picking === "prerequisite" ? "Prerequisites" : "Checkpoints"
  const legend = (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
      <span
        className="flex items-center gap-1.5"
        title="Every prerequisite group must be satisfied"
      >
        <span
          className="w-4 border-t-2 border-graph-prerequisite"
          aria-hidden
        />
        Prerequisites
      </span>
      {hasLines && (
        <span
          className="flex items-center gap-1.5"
          title="An achievement line points to its first checkpoint"
        >
          <span className="w-4 border-t-3 border-graph-line" aria-hidden />
          Line start
        </span>
      )}
      {hasCheckpoints && <span>Numbers show checkpoint order</span>}
    </div>
  )

  return (
    <footer className="@container flex flex-wrap items-center justify-between gap-1 border-t px-2 py-1 text-xs text-muted-foreground lg:gap-2 lg:px-4 lg:py-2">
      {isDesktop && !compact && !picking ? (
        legend
      ) : (
        <Popover>
          <PopoverTrigger asChild>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              className={cn(
                "px-2 max-lg:h-10",
                picking && "w-10",
                selectedId !== null && "@max-[24rem]:w-10",
              )}
              aria-label="Graph legend"
            >
              <List />
              {!picking && (
                <span
                  className={cn(selectedId !== null && "@max-[24rem]:sr-only")}
                >
                  Legend
                </span>
              )}
            </Button>
          </PopoverTrigger>
          <PopoverContent
            side="top"
            align="start"
            collisionPadding={12}
            aria-label="Graph legend"
            className="text-xs"
          >
            {legend}
          </PopoverContent>
        </Popover>
      )}
      {picking ? (
        <>
          <div className="min-w-0 flex-1 pl-1" role="status">
            <p className="font-medium text-foreground">
              {pickLabel} ({pickedCount})
            </p>
            <p>
              {picking === "checkpoint" ? "Pick in order. " : ""}
              Select again to remove.
            </p>
          </div>
          <Button
            type="button"
            size="sm"
            className="max-lg:h-10"
            aria-label="Done picking"
            onClick={onFinishPicking}
          >
            <Check /> Done
          </Button>
        </>
      ) : (
        selectedId !== null && (
          <div className="ml-auto flex flex-wrap gap-2 text-foreground @max-[21rem]:gap-1">
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="h-10 lg:hidden @max-[21rem]:w-10"
              aria-label="Edit achievement details"
              onClick={() => onSelectAchievement(selectedId)}
            >
              <Pencil />
              <span className="@max-[21rem]:sr-only">Details</span>
            </Button>
            {onSelectPrerequisites && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                className="max-lg:h-10"
                aria-label="Edit prerequisites"
                onClick={() => onSelectPrerequisites(selectedId)}
              >
                <GitBranch />
                Edit prerequisites
              </Button>
            )}
          </div>
        )
      )}
    </footer>
  )
}
