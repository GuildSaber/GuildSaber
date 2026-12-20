import {
  ArrowDown,
  ArrowUp,
  Focus,
  GitBranch,
  Maximize,
  Minus,
  Pencil,
  Plus,
} from "lucide-react"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import { CheckpointSelect } from "@/features/achievement-editor/components/CheckpointSelect"

interface GraphToolbarProps {
  titleId: string
  scale: number
  minZoom: number
  maxZoom: number
  centerLabel: string
  onZoomIn: () => void
  onZoomOut: () => void
  onResetZoom: () => void
  onFit: () => void
  onCenterSelection?: () => void
  focusedLine?: GraphAchievementLine
  checkpoints: ReadonlyArray<{ id: number; name: string }>
  visibleStep: number
  atLineStart: boolean
  onFocusLine: (line: GraphAchievementLine | null) => void
  onEditLine: (id: GraphAchievementLine["id"]) => void
  onNavigateCheckpoint: (index: number) => void
}

export function GraphToolbar({
  titleId,
  scale,
  minZoom,
  maxZoom,
  centerLabel,
  onZoomIn,
  onZoomOut,
  onResetZoom,
  onFit,
  onCenterSelection,
  focusedLine,
  checkpoints,
  visibleStep,
  atLineStart,
  onFocusLine,
  onEditLine,
  onNavigateCheckpoint,
}: GraphToolbarProps) {
  return (
    <div className="achievement-graph-toolbar @container">
      <header className="flex flex-wrap items-center justify-between gap-x-2 gap-y-2 border-b px-3 py-1 lg:gap-x-4 lg:px-4 lg:py-2.5">
        <h2
          id={titleId}
          className="flex min-w-0 flex-1 items-center gap-2 text-sm font-semibold"
        >
          <GitBranch
            className="size-4 shrink-0 text-primary max-[360px]:hidden"
            aria-hidden="true"
          />
          <span className="min-w-0 truncate" title={focusedLine?.name}>
            {focusedLine ? (
              focusedLine.name
            ) : (
              <>
                <span className="@min-[28rem]:hidden">Graph</span>
                <span className="hidden @min-[28rem]:inline">
                  Prerequisite graph
                </span>
              </>
            )}
          </span>
        </h2>
        <ButtonGroup aria-label="Graph view controls" className="items-center">
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            className="max-sm:size-10"
            aria-label="Zoom out"
            title="Zoom out"
            disabled={scale <= minZoom}
            onClick={onZoomOut}
          >
            <Minus />
          </Button>
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="w-11 px-0 font-mono text-xs text-muted-foreground tabular-nums select-none max-sm:h-11"
            title="Reset zoom to 100%"
            aria-label={`Zoom ${Math.round(scale * 100)}%. Reset zoom to 100%`}
            onClick={onResetZoom}
          >
            {Math.round(scale * 100)}%
          </Button>
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            className="max-sm:size-10"
            aria-label="Zoom in"
            title="Zoom in"
            disabled={scale >= maxZoom}
            onClick={onZoomIn}
          >
            <Plus />
          </Button>
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            className="max-sm:size-10"
            aria-label={focusedLine ? "Fit line" : "Fit graph"}
            title={focusedLine ? "Fit line" : "Fit graph"}
            onClick={onFit}
          >
            <Maximize />
          </Button>
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            className="max-sm:size-10"
            aria-label={centerLabel}
            title={centerLabel}
            disabled={!onCenterSelection}
            onClick={onCenterSelection}
          >
            <Focus />
          </Button>
        </ButtonGroup>
      </header>

      {focusedLine && (
        <div className="flex items-center justify-between gap-2 border-b px-3 py-2 sm:flex-wrap sm:px-4">
          <div className="flex max-w-full min-w-0 items-center gap-1">
            <Button
              type="button"
              size="icon-sm"
              variant="ghost"
              className="max-sm:size-10"
              aria-label={`Edit line “${focusedLine.name}”`}
              title={`Edit line “${focusedLine.name}”`}
              onClick={() => onEditLine(focusedLine.id)}
            >
              <Pencil />
            </Button>
            <Button
              type="button"
              variant="secondary"
              size="xs"
              className="min-w-0 shrink max-sm:h-10"
              onClick={() => onFocusLine(null)}
              title="Show all prerequisites"
            >
              <span className="truncate">Full graph</span>
            </Button>
          </div>

          {checkpoints.length > 0 && (
            <div
              className="flex min-w-0 items-center gap-1"
              role="group"
              aria-label="Checkpoint navigation"
            >
              <CheckpointSelect
                checkpoints={checkpoints}
                className="h-7 max-w-36 px-1.5 max-sm:max-w-28"
                aria-label="Jump to checkpoint"
                value={
                  visibleStep >= 0 || atLineStart ? visibleStep : "summary"
                }
                onChange={(event) =>
                  onNavigateCheckpoint(Number(event.target.value))
                }
              >
                <option value="summary" disabled>
                  {checkpoints.length}{" "}
                  {checkpoints.length === 1 ? "checkpoint" : "checkpoints"}
                </option>
                <option value={-1}>Line start</option>
              </CheckpointSelect>
              <Button
                type="button"
                variant="ghost"
                size="icon-sm"
                className="max-sm:size-10"
                aria-label={
                  visibleStep === 0 ? "Go to line start" : "Previous checkpoint"
                }
                title={
                  visibleStep === 0 ? "Go to line start" : "Previous checkpoint"
                }
                disabled={visibleStep < 0}
                onClick={() => onNavigateCheckpoint(visibleStep - 1)}
              >
                <ArrowDown />
              </Button>
              <Button
                type="button"
                variant="ghost"
                size="icon-sm"
                className="max-sm:size-10"
                aria-label={
                  visibleStep < 0 ? "First checkpoint" : "Next checkpoint"
                }
                title={visibleStep < 0 ? "First checkpoint" : "Next checkpoint"}
                disabled={visibleStep >= checkpoints.length - 1}
                onClick={() => onNavigateCheckpoint(visibleStep + 1)}
              >
                <ArrowUp />
              </Button>
            </div>
          )}
        </div>
      )}
    </div>
  )
}
