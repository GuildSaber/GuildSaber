import { Button } from "@/components/ui/button"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import { GraphScene, type GraphPickKind } from "@/features/achievement-editor/components/GraphCanvas/GraphScene"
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
import { arrowDirections, type GraphNodeId, type ViewportNode } from "@/features/achievement-editor/graph/graphViewport"
import { useGraphViewport } from "@/features/achievement-editor/hooks/useGraphViewport"
import { cn } from "@/lib/utils"
import { GitBranch, List, Pencil } from "lucide-react"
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
import "./graphCanvas.css"

export interface GraphCanvasHandle {
  centerSelection: () => void
}

interface GraphCanvasProps {
  ref?: Ref<GraphCanvasHandle>
  achievements: readonly GraphAchievement[]
  lines: readonly GraphAchievementLine[]
  /** Use saved lines for placement while picking so toggling a checkpoint cannot move the badge under the pointer. */
  layoutLines: readonly GraphAchievementLine[]
  selectedAchievementId: number | null
  focusedLine?: GraphAchievementLine
  mainLineId?: number | null
  editingLineId?: GraphAchievementLine["id"]
  onSelectAchievement: (id: number) => void
  onEditLine: (id: GraphAchievementLine["id"], focus?: "checkpoints") => void
  onNavigateLineStart: (id: GraphAchievementLine["id"]) => void
  onNavigateCheckpoint: (id: number) => void
  preferredLineId?: GraphAchievementLine["id"]
  onPreferLine: (id?: GraphAchievementLine["id"]) => void
  onFocusLine: (line: GraphAchievementLine | null) => void
  onSelectPrerequisites?: (id: number) => void
  pickingAchievement?: GraphPickKind
  pickedAchievementIds?: readonly number[]
  onCancelPickAchievement?: () => void
  className?: string
}

export function GraphCanvas({
  ref,
  achievements,
  lines,
  layoutLines,
  selectedAchievementId,
  focusedLine,
  mainLineId,
  editingLineId,
  onSelectAchievement,
  onFocusLine,
  preferredLineId,
  onPreferLine,
  onEditLine,
  onNavigateLineStart,
  onNavigateCheckpoint,
  onSelectPrerequisites,
  pickingAchievement,
  pickedAchievementIds,
  onCancelPickAchievement,
  className,
}: GraphCanvasProps) {
  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const titleId = useId()
  const instructionsId = useId()
  const viewport = useRef<HTMLDivElement>(null)
  const [viewportSize, setViewportSize] = useState<Size>({ width: 1, height: 1 })
  const [keyboardNodeId, setKeyboardNodeId] = useState<GraphNodeId>()
  const compact = viewportSize.width < 560
  const contextGraph = useMemo(
    () => layoutGraph(achievements, compact, { lines: layoutLines, showLineOrigins: !pickingAchievement }),
    [achievements, compact, layoutLines, pickingAchievement],
  )
  const focusedGraph = useMemo(
    () =>
      focusedLine && !pickingAchievement
        ? layoutAchievementLine(contextGraph.achievementsById, focusedLine)
        : undefined,
    [contextGraph.achievementsById, focusedLine, pickingAchievement],
  )
  const memberLines = useMemo(
    () =>
      selectedAchievementId === null
        ? []
        : lines.filter(({ achievementIds }) => achievementIds.includes(selectedAchievementId)),
    [lines, selectedAchievementId],
  )
  const checkpointLine =
    (pickingAchievement === "checkpoint" ? undefined : focusedLine) ??
    lines.find(({ id }) => id === editingLineId) ??
    memberLines.find(({ id }) => id === preferredLineId) ??
    memberLines.find(({ id }) => id === mainLineId) ??
    memberLines.at(0)
  const scope = pickingAchievement ? null : (focusedLine?.id ?? null)
  const graph = focusedGraph ?? contextGraph
  const checkpoints = [...new Set(checkpointLine?.achievementIds)].flatMap((id) => {
    const achievement = graph.achievementsById.get(id)

    return achievement && graph.positions.has(id) ? [{ id, name: achievement.name }] : []
  })
  const entry =
    graph.lineOrigins.get(focusedLine?.id ?? mainLineId ?? "draft") ?? graph.lineOrigins.values().next().value
  const selectedId: GraphNodeId | undefined =
    selectedAchievementId ?? (editingLineId === undefined ? undefined : `line-${editingLineId}`)
  const nodes = useMemo(() => {
    const result = new Map<GraphNodeId, ViewportNode>(graph.positions)

    for (const { line: origin, position } of graph.lineOrigins.values()) {
      result.set(`line-${origin.id}`, { ...position, width: lineOriginWidth, height: lineOriginHeight })
    }

    return result
  }, [graph])
  const selectedPosition = selectedId === undefined ? undefined : nodes.get(selectedId)
  const { transform, minZoom, maxZoom, zoomIn, zoomOut, resetZoom, fit, centerSelection, reveal, viewportBindings } =
    useGraphViewport({ viewport, viewportSize, scope, graph, entry, selectedId, selectedPosition })
  useImperativeHandle(ref, () => ({ centerSelection: () => centerSelection?.() }), [centerSelection])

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
  const picked = useMemo(() => pickedAchievementIds && new Set(pickedAchievementIds), [pickedAchievementIds])
  const excludedId = pickingAchievement === "prerequisite" ? selectedAchievementId : null
  const focusableIds = useMemo(() => [...nodes.keys()].filter((id) => id !== excludedId), [nodes, excludedId])
  const entryId: GraphNodeId | undefined = entry && `line-${entry.line.id}`
  const tabStop = [keyboardNodeId, selectedId, entryId, focusableIds.at(0)].find(
    (id): id is GraphNodeId => id !== undefined && focusableIds.includes(id),
  )
  const visibleStep = checkpoints.findIndex(({ id }) => id === selectedAchievementId)
  const atLineStart =
    checkpointLine !== undefined &&
    selectedAchievementId === null &&
    (focusedGraph !== undefined || editingLineId === checkpointLine.id)
  const centerLabel = editingLineId === undefined ? "Center selected achievement" : "Center line start"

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

        const dx = point.x - origin.x + ((point.width ?? nodeWidth) - (origin.width ?? nodeWidth)) / 2
        const dy = point.y - origin.y + ((point.height ?? nodeHeight) - (origin.height ?? nodeHeight)) / 2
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
    onPreferLine(checkpointLine?.id)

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
      <span className="flex items-center gap-1.5" title="Every prerequisite group must be satisfied">
        <span className="achievement-graph-prerequisite-key w-4 border-t-2" aria-hidden="true" />
        Prerequisites
      </span>
      {graph.lineOrigins.size > 0 && (
        <span className="flex items-center gap-1.5" title="An achievement line points to its first checkpoint">
          <span className="achievement-graph-line-key w-4 border-t-[3px]" aria-hidden="true" />
          Line start
        </span>
      )}
      {checkpointLine && (checkpoints.length > 0 || pickingAchievement === "checkpoint") && (
        <span className="flex max-w-full min-w-0 items-center gap-1.5">
          <span className="achievement-graph-line-key w-4 shrink-0 border-t-2 border-dashed" aria-hidden="true" />
          {!focusedLine && !pickingAchievement && memberLines.length > 1 ? (
            <label className="flex min-w-0 items-center gap-1.5">
              <span>Checkpoint order</span>
              <select
                className="border-input bg-background text-foreground min-w-0 rounded-md border px-1.5 py-1 text-xs max-sm:h-10"
                value={checkpointLine.id}
                onChange={(event) => onPreferLine(Number(event.target.value))}
              >
                {memberLines.map(({ id, name }) => (
                  <option key={id} value={id}>
                    {name}
                  </option>
                ))}
              </select>
            </label>
          ) : (
            <span className="wrap-anywhere">Checkpoint order · {checkpointLine.name}</span>
          )}
        </span>
      )}
      {!checkpointLine && !pickingAchievement && lines.some(({ achievementIds }) => achievementIds.length) && (
        <span>
          {selectedAchievementId === null
            ? "Select a checkpoint to see its line."
            : "This achievement is outside all lines."}
        </span>
      )}
    </div>
  )

  return (
    <section
      aria-labelledby={titleId}
      className={cn("bg-card flex min-w-0 flex-col overflow-hidden rounded-xl border", className)}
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
        focusedLine={focusedLine}
        viewingFocusedLine={Boolean(focusedGraph)}
        checkpointLine={checkpointLine}
        checkpoints={checkpoints}
        visibleStep={visibleStep}
        atLineStart={atLineStart}
        picking={Boolean(pickingAchievement)}
        onFocusLine={onFocusLine}
        onEditLine={onEditLine}
        onNavigateCheckpoint={goToStep}
      />

      {pickingAchievement && (
        <div className="bg-primary/10 text-foreground flex flex-wrap items-center justify-between gap-2 border-b px-3 py-2 text-xs sm:px-4">
          <p role="status" className="flex items-center gap-2">
            <GitBranch className="text-primary size-4" aria-hidden="true" />
            {pickingAchievement === "prerequisite"
              ? "Pick prerequisites for this group."
              : "Pick checkpoints in order."}
            {" Select again to remove."}
          </p>
          {onCancelPickAchievement && (
            <Button type="button" size="xs" variant="outline" className="max-sm:h-10" onClick={onCancelPickAchievement}>
              Done picking
            </Button>
          )}
        </div>
      )}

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
          Swipe, scroll, drag the background, or use the arrow keys to pan. Pinch or use plus and minus to zoom. Press
          zero to fit the graph. Tab to the nodes, then use the arrow keys to move between achievements and line starts.
          Press Enter to select the focused node.
        </p>
        {graph.positions.size === 0 && graph.lineOrigins.size === 0 && (
          <div className="text-muted-foreground pointer-events-none absolute inset-0 flex flex-col items-center justify-center gap-3 px-4 text-center text-sm">
            <GitBranch className="size-7" aria-hidden="true" />
            <p>Achievements and lines will appear here as you add them.</p>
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
            prerequisiteTargetIds={focusedGraph?.checkpointIds}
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

      <footer className="text-muted-foreground flex flex-wrap items-center gap-x-1 gap-y-1 border-t px-2 py-1 pr-16 text-xs lg:justify-between lg:gap-x-4 lg:gap-y-2 lg:px-4 lg:py-2.5">
        {isDesktop ? (
          legend
        ) : (
          <Popover>
            <PopoverTrigger asChild>
              <Button type="button" variant="ghost" size="sm" className="h-11 px-2" aria-label="Graph legend">
                <List /> Legend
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
        {selectedAchievementId !== null && !pickingAchievement && (
          <div className="flex flex-wrap gap-2">
            <Button
              type="button"
              size="xs"
              variant="outline"
              className="h-11 lg:hidden"
              aria-label="Edit achievement"
              onClick={() => onSelectAchievement(selectedAchievementId)}
            >
              <Pencil />
              Edit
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
                <span className="lg:hidden">Prerequisites</span>
                <span className="hidden lg:inline">Edit prerequisites</span>
              </Button>
            )}
          </div>
        )}
      </footer>
    </section>
  )
}
