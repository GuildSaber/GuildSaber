import { GitBranch } from "lucide-react"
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
import { isDefined } from "remeda"
import { GraphFooter } from "@/features/achievement-editor/components/GraphCanvas/GraphFooter"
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

const gridSpacing = 18

function GraphGrid({ transform }: { transform: string }) {
  const patternId = useId()

  return (
    <svg aria-hidden className="pointer-events-none absolute inset-0 size-full">
      <defs>
        <pattern
          id={patternId}
          patternUnits="userSpaceOnUse"
          patternTransform={transform}
          x={-gridSpacing / 2}
          y={-gridSpacing / 2}
          width={gridSpacing}
          height={gridSpacing}
        >
          <circle
            cx={gridSpacing / 2}
            cy={gridSpacing / 2}
            r={1}
            className="fill-border"
          />
        </pattern>
      </defs>
      <rect width="100%" height="100%" fill={`url(#${patternId})`} />
    </svg>
  )
}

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
  const titleId = useId()
  const instructionsId = useId()
  const viewport = useRef<HTMLDivElement>(null)

  const [viewportSize, setViewportSize] = useState<Size>({
    width: 1,
    height: 1,
  })
  const [keyboardNodeId, setKeyboardNodeId] = useState<GraphNodeId>()

  const checkpointLine = pickingAchievement ? undefined : focusedLine
  const scope = checkpointLine?.id ?? null

  const isCompact = viewportSize.width < 560

  const graph = useMemo(
    () =>
      checkpointLine
        ? layoutAchievementLine(
            new Map(
              achievements.map((achievement) => [achievement.id, achievement]),
            ),
            checkpointLine,
          )
        : layoutGraph(achievements, isCompact, layoutLines),
    [achievements, isCompact, layoutLines, checkpointLine],
  )

  const checkpoints = useMemo(
    () =>
      [...new Set(checkpointLine?.achievementIds)].flatMap((id) => {
        const achievement = graph.achievementsById.get(id)

        return achievement && graph.positions.has(id)
          ? [{ id, name: achievement.name }]
          : []
      }),
    [checkpointLine, graph],
  )

  const entry = graph.lineOrigins.values().next().value
  const selectedId: GraphNodeId | undefined =
    selectedAchievementId ??
    (!isDefined(editingLineId) ? undefined : `line-${editingLineId}`)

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

  const selectedPosition = isDefined(selectedId)
    ? nodes.get(selectedId)
    : undefined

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
  const sceneTransform = `matrix(${zoomLevel}, 0, 0, ${zoomLevel}, ${panX}, ${panY})`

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
  ].find((id): id is GraphNodeId => isDefined(id) && focusableIds.includes(id))
  const visibleStep = checkpoints.findIndex(
    ({ id }) => id === selectedAchievementId,
  )
  const centerLabel =
    !entry || !isDefined(editingLineId)
      ? "Center selected achievement"
      : "Center line start"

  const isAtLineStart =
    isDefined(checkpointLine) && selectedAchievementId === null
  const hasSelection =
    selectedAchievementId !== null && graph.positions.has(selectedAchievementId)
  const isEmpty = graph.positions.size === 0 && graph.lineOrigins.size === 0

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

      if (isDefined(nearestId)) {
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
    [reveal, setKeyboardNodeId],
  )

  function goToStep(index: number) {
    if (index === -1 && checkpointLine) {
      onNavigateLineStart(checkpointLine.id)

      return
    }

    const checkpoint = checkpoints.at(index)

    if (checkpoint) {
      onNavigateCheckpoint(checkpoint.id)
    }
  }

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
        atLineStart={isAtLineStart}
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
        className="relative min-h-24 flex-1 cursor-grab touch-none overflow-clip bg-background -outline-offset-3 focus-visible:outline-2 focus-visible:outline-ring data-[panning=true]:cursor-grabbing data-[panning=true]:select-none"
        {...viewportBindings}
      >
        <GraphGrid transform={sceneTransform} />
        <p id={instructionsId} className="sr-only">
          Swipe, scroll, drag the background, or use the arrow keys to pan.
          Pinch or use plus and minus to zoom. Press zero to fit the graph. Tab
          to the nodes, then use the arrow keys to move between achievements and
          line starts. Press Enter to select the focused node.
        </p>
        {isEmpty && (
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
          className="pointer-events-none absolute top-0 left-0 origin-top-left"
          style={{
            width: graph.size.width,
            height: graph.size.height,
            transform: sceneTransform,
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

      <GraphFooter
        compact={isCompact}
        hasLines={graph.lineOrigins.size > 0}
        hasCheckpoints={checkpoints.length > 0}
        selectedId={hasSelection ? selectedAchievementId : null}
        picking={pickingAchievement}
        pickedCount={picked?.size ?? 0}
        onFinishPicking={onFinishPicking}
        onSelectAchievement={onSelectAchievement}
        onSelectPrerequisites={onSelectPrerequisites}
      />
    </section>
  )
}
