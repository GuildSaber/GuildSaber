import { Check, GitBranch, List, Pencil } from "lucide-react"
import {
  useCallback,
  useEffect,
  useId,
  useImperativeHandle,
  useMemo,
  useRef,
  useState,
  type KeyboardEvent,
  type Ref,
} from "react"
import { useMediaQuery } from "usehooks-ts"
import { Button } from "@/components/ui/button"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import {
  GraphScene,
  type GraphPickKind,
} from "@/features/achievement-editor/components/GraphCanvas/GraphScene"
import { GraphToolbar } from "@/features/achievement-editor/components/GraphCanvas/GraphToolbar"
import {
  layoutAchievementLine,
  layoutGraph,
  lineOriginHeight,
  lineOriginWidth,
  nodeHeight,
  nodeWidth,
  type GraphAchievement,
  type GraphAchievementLine,
  type Size,
} from "@/features/achievement-editor/graph/graphLayout"
import {
  arrowDirections,
  type GraphNodeId,
  type ViewportNode,
} from "@/features/achievement-editor/graph/graphViewport"
import { useGraphViewport } from "@/features/achievement-editor/hooks/useGraphViewport"
import { cn } from "@/lib/utils"
import "./graphCanvas.css"

export interface GraphCanvasHandle {
  centerSelection: () => void
}

interface GraphCanvasProps {
  ref?: Ref<GraphCanvasHandle>
  achievements: readonly GraphAchievement[]
  /** Use saved lines for placement while picking so toggling a checkpoint cannot move the badge under the pointer. */
  layoutLines: readonly GraphAchievementLine[]
  selectedAchievementId: number | null
  focusedLine?: GraphAchievementLine
  editingLineId?: GraphAchievementLine["id"]
  onSelectAchievement: (id: number) => void
  onEditLine: (id: GraphAchievementLine["id"], focus?: "checkpoints") => void
  onNavigateLineStart: (id: GraphAchievementLine["id"]) => void
  onNavigateCheckpoint: (id: number) => void
  onFocusLine: (line: GraphAchievementLine | null) => void
  onSelectPrerequisites?: (id: number) => void
  pickingAchievement?: GraphPickKind
  pickedAchievementIds?: readonly number[]
  onFinishPicking: () => void
  className?: string
}

export function GraphCanvas({
  ref,
  achievements,
  layoutLines,
  selectedAchievementId,
  focusedLine,
  editingLineId,
  onSelectAchievement,
  onFocusLine,
  onEditLine,
  onNavigateLineStart,
  onNavigateCheckpoint,
  onSelectPrerequisites,
  pickingAchievement,
  pickedAchievementIds,
  onFinishPicking,
  className,
}: GraphCanvasProps) {
  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const titleId = useId()
  const instructionsId = useId()
  const viewport = useRef<HTMLDivElement>(null)
  const [viewportSize, setViewportSize] = useState<Size>({
    width: 1,
    height: 1,
  })
  const [keyboardNodeId, setKeyboardNodeId] = useState<GraphNodeId>()
  const compact = viewportSize.width < 560
  const checkpointLine = pickingAchievement ? undefined : focusedLine
  const scope = checkpointLine?.id ?? null
  const graph = useMemo(
    () =>
      checkpointLine
        ? layoutAchievementLine(
            new Map(
              achievements.map((achievement) => [achievement.id, achievement]),
            ),
            checkpointLine,
          )
        : layoutGraph(achievements, compact, layoutLines),
    [achievements, compact, layoutLines, checkpointLine],
  )
  const checkpoints = [...new Set(checkpointLine?.achievementIds)].flatMap(
    (id) => {
      const achievement = graph.achievementsById.get(id)

      return achievement && graph.positions.has(id)
        ? [{ id, name: achievement.name }]
        : []
    },
  )
  const entry = graph.lineOrigins.values().next().value
  const selectedId: GraphNodeId | undefined =
    selectedAchievementId ??
    (editingLineId === undefined ? undefined : `line-${editingLineId}`)
  const nodes = useMemo(() => {
    const result = new Map<GraphNodeId, ViewportNode>(graph.positions)

    for (const { line: origin, position } of graph.lineOrigins.values()) {
      result.set(`line-${origin.id}`, {
        ...position,
        width: lineOriginWidth,
        height: lineOriginHeight,
      })
    }

    return result
  }, [graph])
  const selectedPosition =
    selectedId === undefined ? undefined : nodes.get(selectedId)
  const {
    transform,
    minZoom,
    maxZoom,
    zoomIn,
    zoomOut,
    resetZoom,
    fit,
    centerSelection,
    reveal,
    viewportBindings,
  } = useGraphViewport({
    viewport,
    viewportSize,
    scope,
    graph,
    entry,
    selectedId,
    selectedPosition,
  })
  useImperativeHandle(
    ref,
    () => ({ centerSelection: () => centerSelection?.() }),
    [centerSelection],
  )

  const { x: panX, y: panY, scale: zoomLevel } = transform
  const coverBounds = useMemo(
    () =>
      viewportSize.width > 1
        ? {
            loadCovers: zoomLevel >= 0.64,
            left: -panX / zoomLevel,
            top: -panY / zoomLevel,
            right: (viewportSize.width - panX) / zoomLevel,
            bottom: (viewportSize.height - panY) / zoomLevel,
          }
        : undefined,
    [zoomLevel, viewportSize, panX, panY],
  )
  const picked = useMemo(
    () => pickedAchievementIds && new Set(pickedAchievementIds),
    [pickedAchievementIds],
  )
  const excludedId =
    pickingAchievement === "prerequisite" ? selectedAchievementId : null
  const focusableIds = useMemo(
    () => [...nodes.keys()].filter((id) => id !== excludedId),
    [nodes, excludedId],
  )
  const entryId: GraphNodeId | undefined = entry && `line-${entry.line.id}`
  const tabStop = [
    keyboardNodeId,
    selectedId,
    entryId,
    focusableIds.at(0),
  ].find(
    (id): id is GraphNodeId => id !== undefined && focusableIds.includes(id),
  )
  const visibleStep = checkpoints.findIndex(
    ({ id }) => id === selectedAchievementId,
  )
  const atLineStart =
    checkpointLine !== undefined && selectedAchievementId === null
  const centerLabel =
    !entry || editingLineId === undefined
      ? "Center selected achievement"
      : "Center line start"

  useEffect(() => {
    const element = viewport.current

    if (!element) {
      return
    }

    const observer = new ResizeObserver(([resize]) => {
      const { width, height } = resize.contentRect

      if (width > 0 && height > 0) {
        setViewportSize({ width, height })
      }
    })
    observer.observe(element)

    return () => observer.disconnect()
  }, [])

  const onNodeKeyDown = useCallback(
    (event: KeyboardEvent<HTMLButtonElement>, origin: ViewportNode) => {
      const direction = arrowDirections[event.key]

      if (!direction || event.ctrlKey || event.metaKey || event.altKey) {
        return
      }

      event.preventDefault()
      let nearestId: GraphNodeId | undefined = undefined
      let shortestDistance = Infinity

      for (const id of focusableIds) {
        const point = nodes.get(id)

        if (!point) {
          continue
        }

        const dx =
          point.x -
          origin.x +
          ((point.width ?? nodeWidth) - (origin.width ?? nodeWidth)) / 2
        const dy =
          point.y -
          origin.y +
          ((point.height ?? nodeHeight) - (origin.height ?? nodeHeight)) / 2
        const forward = dx * direction.x + dy * direction.y
        const across = Math.abs(dx * direction.y - dy * direction.x)
        const distance = Math.hypot(forward, across * 2)

        if (forward > 0 && distance < shortestDistance) {
          nearestId = id
          shortestDistance = distance
        }
      }

      if (nearestId !== undefined) {
        viewport.current
          ?.querySelector<HTMLButtonElement>(`[data-graph-node="${nearestId}"]`)
          ?.focus({ preventScroll: true })
      }
    },
    [focusableIds, nodes],
  )

  const onNodeFocus = useCallback(
    (id: GraphNodeId, position: ViewportNode) => {
      setKeyboardNodeId(id)
      reveal(position)
    },
    [reveal],
  )

  function goToStep(index: number) {
    if (index === -1 && checkpointLine) {
      onNavigateLineStart(checkpointLine.id)

      return
    }

    const checkpoint = checkpoints.find((_, step) => step === index)

    if (checkpoint) {
      onNavigateCheckpoint(checkpoint.id)
    }
  }

  const legend = (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
      <span
        className="flex items-center gap-1.5"
        title="Every prerequisite group must be satisfied"
      >
        <span
          className="achievement-graph-prerequisite-key w-4 border-t-2"
          aria-hidden="true"
        />
        Prerequisites
      </span>
      {graph.lineOrigins.size > 0 && (
        <span
          className="flex items-center gap-1.5"
          title="An achievement line points to its first checkpoint"
        >
          <span
            className="achievement-graph-line-key w-4 border-t-[3px]"
            aria-hidden="true"
          />
          Line start
        </span>
      )}
      {checkpointLine && checkpoints.length > 0 && (
        <span>Numbers show checkpoint order</span>
      )}
    </div>
  )

  return (
    <section
      aria-labelledby={titleId}
      className={cn("flex min-w-0 flex-col overflow-hidden bg-card", className)}
    >
      <GraphToolbar
        titleId={titleId}
        scale={transform.scale}
        minZoom={minZoom}
        maxZoom={maxZoom}
        centerLabel={centerLabel}
        onZoomIn={zoomIn}
        onZoomOut={zoomOut}
        onResetZoom={resetZoom}
        onFit={fit}
        onCenterSelection={centerSelection}
        focusedLine={checkpointLine}
        checkpoints={checkpoints}
        visibleStep={visibleStep}
        atLineStart={atLineStart}
        onFocusLine={onFocusLine}
        onEditLine={onEditLine}
        onNavigateCheckpoint={goToStep}
      />

      <div
        ref={viewport}
        role="group"
        aria-label="Achievement graph canvas"
        aria-describedby={instructionsId}
        tabIndex={0}
        className="achievement-graph-viewport min-h-24 flex-1"
        {...viewportBindings}
      >
        <p id={instructionsId} className="sr-only">
          Swipe, scroll, drag the background, or use the arrow keys to pan.
          Pinch or use plus and minus to zoom. Press zero to fit the graph. Tab
          to the nodes, then use the arrow keys to move between achievements and
          line starts. Press Enter to select the focused node.
        </p>
        {graph.positions.size === 0 && graph.lineOrigins.size === 0 && (
          <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center gap-3 px-4 text-center text-sm text-muted-foreground">
            <GitBranch className="size-7" aria-hidden="true" />
            <p>
              {pickingAchievement
                ? "Create an achievement first to start picking."
                : "No prerequisites yet. Open an achievement and add a prerequisite group to connect it."}
            </p>
          </div>
        )}
        <div
          className="achievement-graph-stage"
          style={{
            width: graph.size.width,
            height: graph.size.height,
            transform: `translate(${transform.x}px, ${transform.y}px) scale(${transform.scale})`,
          }}
        >
          <GraphScene
            achievements={achievements}
            coverBounds={coverBounds}
            graph={graph}
            line={checkpointLine}
            editingLineId={editingLineId}
            prerequisiteTargetIds={graph.checkpointIds}
            selectedAchievementId={selectedAchievementId}
            pickingAchievement={pickingAchievement}
            picked={picked}
            excludedId={excludedId}
            tabStop={tabStop}
            onEditLine={onEditLine}
            onSelectAchievement={onSelectAchievement}
            onNodeFocus={onNodeFocus}
            onNodeKeyDown={onNodeKeyDown}
          />
        </div>
      </div>

      <footer className="flex flex-wrap items-center gap-x-1 gap-y-1 border-t px-2 py-1 text-xs text-muted-foreground lg:justify-between lg:gap-x-4 lg:gap-y-2 lg:px-4 lg:py-2.5">
        {isDesktop && !pickingAchievement ? (
          legend
        ) : (
          <Popover>
            <PopoverTrigger asChild>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className={cn(
                  "h-11 px-2",
                  pickingAchievement && "size-10",
                  selectedAchievementId !== null && "max-[400px]:w-10",
                )}
                aria-label="Graph legend"
              >
                <List />{" "}
                {!pickingAchievement && (
                  <span
                    className={cn(
                      selectedAchievementId !== null && "max-[400px]:sr-only",
                    )}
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
        {pickingAchievement && (
          <>
            <div className="min-w-0 flex-1 pl-1" role="status">
              <p className="font-medium text-foreground">
                {pickingAchievement === "prerequisite"
                  ? "Prerequisites"
                  : "Checkpoints"}{" "}
                · {picked?.size ?? 0}
              </p>
              <p>
                {pickingAchievement === "checkpoint" ? "Pick in order. " : ""}
                Select again to remove.
              </p>
            </div>
            <Button
              type="button"
              size="sm"
              className="max-lg:h-11"
              aria-label="Done picking"
              onClick={onFinishPicking}
            >
              <Check /> Done
            </Button>
          </>
        )}
        {selectedAchievementId !== null &&
          graph.positions.has(selectedAchievementId) &&
          !pickingAchievement && (
            <div className="ml-auto flex flex-wrap gap-2 text-foreground max-[380px]:gap-1">
              <Button
                type="button"
                size="xs"
                variant="outline"
                className="h-11 max-[380px]:w-10 lg:hidden"
                aria-label="Edit achievement details"
                onClick={() => onSelectAchievement(selectedAchievementId)}
              >
                <Pencil />
                <span className="max-[380px]:sr-only">Details</span>
              </Button>
              {onSelectPrerequisites && (
                <Button
                  type="button"
                  size="xs"
                  variant="outline"
                  className="max-lg:h-11"
                  aria-label="Edit prerequisites"
                  onClick={() => onSelectPrerequisites(selectedAchievementId)}
                >
                  <GitBranch />
                  Edit prerequisites
                </Button>
              )}
            </div>
          )}
      </footer>
    </section>
  )
}
