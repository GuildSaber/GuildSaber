import { Button } from "@/components/ui/button"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import { ArrowDown, ArrowUp, Focus, GitBranch, Maximize, Minus, Pencil, Plus } from "lucide-react"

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
  viewingFocusedLine: boolean
  checkpointLine?: GraphAchievementLine
  checkpoints: ReadonlyArray<{ id: number; name: string }>
  visibleStep: number
  atLineStart: boolean
  picking: boolean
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
  viewingFocusedLine,
  checkpointLine,
  checkpoints,
  visibleStep,
  atLineStart,
  picking,
  onFocusLine,
  onEditLine,
  onNavigateCheckpoint,
}: GraphToolbarProps) {
  return (
    <div className="achievement-graph-toolbar">
      <header className="flex flex-wrap items-center justify-between gap-x-2 gap-y-2 border-b px-3 py-1 lg:gap-x-4 lg:px-4 lg:py-2.5">
        <h2 id={titleId} className="flex min-w-0 flex-1 items-center gap-2 text-sm font-semibold">
          <GitBranch className="text-primary size-4 shrink-0" aria-hidden="true" />
          <span className="min-w-0 truncate" title={viewingFocusedLine ? focusedLine?.name : undefined}>
            {viewingFocusedLine ? (
              focusedLine?.name
            ) : (
              <>
                <span className="lg:hidden">Graph</span>
                <span className="hidden lg:inline">Achievement graph</span>
              </>
            )}
          </span>
        </h2>
        <div role="group" aria-label="Graph view controls" className="flex items-center gap-1">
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
            className="text-muted-foreground w-11 px-0 font-mono text-xs tabular-nums select-none max-sm:h-11"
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
            aria-label={viewingFocusedLine ? "Fit line" : "Fit graph"}
            title={viewingFocusedLine ? "Fit line" : "Fit graph"}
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
        </div>
      </header>

      {!picking && checkpointLine && (
        <div className="flex items-center justify-between gap-2 border-b px-3 py-2 sm:flex-wrap sm:px-4">
          <div className="flex max-w-full min-w-0 items-center gap-1">
            <Button
              type="button"
              size="icon-sm"
              variant="ghost"
              className="max-sm:size-10"
              aria-label={`Edit ${checkpointLine.name} line`}
              title={`Edit ${checkpointLine.name} line`}
              onClick={() => onEditLine(checkpointLine.id)}
            >
              <Pencil />
            </Button>
            <Button
              type="button"
              variant={viewingFocusedLine ? "secondary" : "outline"}
              size="xs"
              className="min-w-0 shrink max-sm:h-10"
              onClick={() => onFocusLine(focusedLine ? null : checkpointLine)}
              title={
                focusedLine ? "Show all achievements" : `Focus on ${checkpointLine.name} and its direct prerequisites`
              }
            >
              <span className="truncate">{focusedLine ? "Full graph" : `Focus ${checkpointLine.name}`}</span>
            </Button>
          </div>

          {checkpoints.length > 0 && (
            <div className="flex min-w-0 items-center gap-1" role="group" aria-label="Checkpoint navigation">
              <select
                className="border-input bg-background h-7 max-w-36 min-w-0 truncate rounded-md border px-1.5 text-xs max-sm:h-10 max-sm:max-w-28"
                aria-label="Jump to checkpoint"
                value={visibleStep >= 0 || atLineStart ? visibleStep : "summary"}
                onChange={(event) => onNavigateCheckpoint(Number(event.target.value))}
              >
                <option value="summary" disabled>
                  {checkpoints.length} {checkpoints.length === 1 ? "checkpoint" : "checkpoints"}
                </option>
                <option value={-1}>Line start</option>
                {checkpoints.map(({ id, name }, index) => (
                  <option key={id} value={index}>
                    {index + 1} · {name}
                  </option>
                ))}
              </select>
              <Button
                type="button"
                variant="ghost"
                size="icon-sm"
                className="max-sm:size-10"
                aria-label={visibleStep === 0 ? "Go to line start" : "Previous checkpoint"}
                title={visibleStep === 0 ? "Go to line start" : "Previous checkpoint"}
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
                aria-label={visibleStep < 0 ? "First checkpoint" : "Next checkpoint"}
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
