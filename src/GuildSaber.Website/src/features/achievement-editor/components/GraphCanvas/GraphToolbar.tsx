import type { ReactNode } from "react"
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
import { ButtonGroup, ButtonGroupSeparator } from "@/components/ui/button-group"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { CheckpointSelect } from "@/features/achievement-editor/components/CheckpointSelect"
import { formatCheckpointCount } from "@/features/achievement-editor/utils/achievementDisplay"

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
  const zoom = Math.round(scale * 100)
  const previousLabel =
    visibleStep === 0 ? "Go to line start" : "Previous checkpoint"
  const nextLabel = visibleStep < 0 ? "First checkpoint" : "Next checkpoint"

  return (
    <header className="@container border-b px-2 py-1 lg:px-4 lg:py-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2
          id={titleId}
          className="flex min-w-0 flex-1 items-center gap-2 text-sm font-semibold"
        >
          <GitBranch
            className="size-4 shrink-0 text-primary @max-[20rem]:hidden"
            aria-hidden
          />
          {focusedLine ? (
            <span className="truncate" title={focusedLine.name}>
              {focusedLine.name}
            </span>
          ) : (
            <>
              <span className="@min-[25rem]:hidden">Graph</span>
              <span className="hidden @min-[25rem]:inline">
                Prerequisite graph
              </span>
            </>
          )}
        </h2>
        <ButtonGroup aria-label="Graph view controls" className="items-center">
          <ToolbarButton
            label="Zoom out"
            disabled={scale <= minZoom}
            onClick={onZoomOut}
          >
            <Minus />
          </ToolbarButton>
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="w-11 px-0 font-mono text-xs text-muted-foreground tabular-nums select-none max-lg:h-10"
            title="Reset zoom to 100%"
            aria-label={`Zoom ${zoom}%. Reset zoom to 100%`}
            onClick={onResetZoom}
          >
            {zoom}%
          </Button>
          <ToolbarButton
            label="Zoom in"
            disabled={scale >= maxZoom}
            onClick={onZoomIn}
          >
            <Plus />
          </ToolbarButton>
          <ButtonGroupSeparator className="mx-1" />
          <ToolbarButton
            label={focusedLine ? "Fit line" : "Fit graph"}
            onClick={onFit}
          >
            <Maximize />
          </ToolbarButton>
          <ToolbarButton
            label={centerLabel}
            disabled={!onCenterSelection}
            onClick={onCenterSelection}
          >
            <Focus />
          </ToolbarButton>
        </ButtonGroup>
        {focusedLine && (
          <div className="flex min-w-0 basis-full items-center justify-between gap-1 @min-[43rem]:basis-auto @min-[43rem]:gap-2">
            <div className="flex items-center gap-1">
              <ToolbarButton
                label={`Edit line “${focusedLine.name}”`}
                onClick={() => onEditLine(focusedLine.id)}
              >
                <Pencil />
              </ToolbarButton>
              <Button
                type="button"
                variant="secondary"
                size="sm"
                className="max-lg:h-10 @max-[21rem]:w-10"
                onClick={() => onFocusLine(null)}
                title="Show all prerequisites"
              >
                <GitBranch className="@min-[21rem]:hidden" />
                <span className="@max-[21rem]:sr-only">Full graph</span>
              </Button>
            </div>
            {checkpoints.length > 0 && (
              <div
                className="flex min-w-0 items-center gap-1"
                role="group"
                aria-label="Checkpoint navigation"
              >
                <CheckpointSelect
                  label="Jump to checkpoint"
                  checkpoints={checkpoints}
                  className="max-w-36 @max-[26rem]:max-w-28 @max-[20rem]:max-w-24"
                  includeStart
                  summary={formatCheckpointCount(checkpoints.length)}
                  current={
                    visibleStep >= 0 || atLineStart ? visibleStep : undefined
                  }
                  onJump={onNavigateCheckpoint}
                />
                <ToolbarButton
                  label={previousLabel}
                  disabled={visibleStep < 0}
                  onClick={() => onNavigateCheckpoint(visibleStep - 1)}
                >
                  <ArrowDown />
                </ToolbarButton>
                <ToolbarButton
                  label={nextLabel}
                  disabled={visibleStep >= checkpoints.length - 1}
                  onClick={() => onNavigateCheckpoint(visibleStep + 1)}
                >
                  <ArrowUp />
                </ToolbarButton>
              </div>
            )}
          </div>
        )}
      </div>
    </header>
  )
}

function ToolbarButton({
  children,
  label,
  disabled,
  onClick,
}: {
  children: ReactNode
  label: string
  disabled?: boolean
  onClick?: () => void
}) {
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          className="max-lg:size-10"
          aria-label={label}
          disabled={disabled}
          onClick={onClick}
        >
          {children}
        </Button>
      </TooltipTrigger>
      <TooltipContent side="top" className="pointer-coarse:hidden">
        {label}
      </TooltipContent>
    </Tooltip>
  )
}
