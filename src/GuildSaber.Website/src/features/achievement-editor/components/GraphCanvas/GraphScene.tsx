import { GraphEdges } from "@/features/achievement-editor/components/GraphCanvas/GraphEdges"
import {
  achievementEmblemSize,
  lineOriginHeight,
  lineOriginWidth,
  nodeHeight,
  nodeWidth,
  type GraphAchievement,
  type GraphAchievementLine,
  type GraphLayout,
  type Point,
} from "@/features/achievement-editor/graph/graphLayout"
import type { GraphNodeId, ViewportNode } from "@/features/achievement-editor/graph/graphViewport"
import { decimalToHex } from "@/utils/color"
import { Crosshair, EyeOff, Flag, ListMusic, Mountain, Route, Trophy, Zap } from "lucide-react"
import { memo, useMemo, useState, type CSSProperties, type KeyboardEvent } from "react"

export type GraphPickKind = "prerequisite" | "checkpoint"

type GraphNeighbor = "Prerequisite of selected achievement" | "Depends on selected achievement" | "Adjacent checkpoint"

interface CoverBounds {
  loadCovers: boolean
  left: number
  top: number
  right: number
  bottom: number
}

const requirementIcons = {
  AccStar: Crosshair,
  DiffStar: Mountain,
  Milestone: Flag,
  RankedMapList: ListMusic,
  XpThreshold: Zap,
} satisfies Record<NonNullable<GraphAchievement["requirementType"]>, typeof Trophy>

interface GraphSceneProps {
  achievements: readonly GraphAchievement[]
  graph: GraphLayout
  line?: GraphAchievementLine
  editingLineId?: GraphAchievementLine["id"]
  prerequisiteTargetIds?: ReadonlySet<number>
  selectedAchievementId: number | null
  pickingAchievement?: GraphPickKind
  picked?: ReadonlySet<number>
  excludedId: number | null
  coverBounds?: CoverBounds
  tabStop?: GraphNodeId
  onEditLine: (id: GraphAchievementLine["id"], focus?: "checkpoints") => void
  onSelectAchievement: (id: number) => void
  onNodeFocus: (id: GraphNodeId, position: ViewportNode) => void
  onNodeKeyDown: (event: KeyboardEvent<HTMLButtonElement>, position: ViewportNode) => void
}

export const GraphScene = memo(function AchievementGraphScene({
  achievements,
  graph,
  line,
  editingLineId,
  prerequisiteTargetIds,
  selectedAchievementId,
  pickingAchievement,
  picked,
  excludedId,
  coverBounds,
  tabStop,
  onEditLine,
  onSelectAchievement,
  onNodeFocus,
  onNodeKeyDown,
}: GraphSceneProps) {
  const checkpointNumbers = useMemo(() => new Map(line?.achievementIds.map((id, index) => [id, index + 1])), [line])
  const [coverAvailability] = useState(() => new Map<string, boolean>())
  const selectedNeighbors = useMemo(() => {
    const neighbors = new Map<number, GraphNeighbor>()

    if (selectedAchievementId === null || !graph.positions.has(selectedAchievementId)) {
      return neighbors
    }

    const checkpoint = checkpointNumbers.get(selectedAchievementId)

    if (line && checkpoint !== undefined) {
      const previous = checkpoint > 1 ? line.achievementIds.at(checkpoint - 2) : undefined
      const next = line.achievementIds.at(checkpoint)

      for (const id of [previous, next]) {
        if (id !== undefined) {
          neighbors.set(id, "Adjacent checkpoint")
        }
      }
    }

    if (!prerequisiteTargetIds || prerequisiteTargetIds.has(selectedAchievementId)) {
      const selected = graph.achievementsById.get(selectedAchievementId)

      for (const group of selected?.prerequisiteGroups ?? []) {
        for (const id of group.achievementIds) {
          neighbors.set(id, "Prerequisite of selected achievement")
        }
      }
    }

    for (const id of prerequisiteTargetIds ?? graph.positions.keys()) {
      if (
        graph.achievementsById
          .get(id)
          ?.prerequisiteGroups.some(({ achievementIds }) => achievementIds.includes(selectedAchievementId))
      ) {
        neighbors.set(id, "Depends on selected achievement")
      }
    }

    neighbors.delete(selectedAchievementId)

    return neighbors
  }, [graph, line, checkpointNumbers, prerequisiteTargetIds, selectedAchievementId])

  function visibleCover(source: string | undefined, { x, y, width = nodeWidth, height = nodeHeight }: ViewportNode) {
    if (
      source &&
      coverBounds &&
      (coverBounds.loadCovers || coverAvailability.get(source)) &&
      x + width > coverBounds.left &&
      x < coverBounds.right &&
      y + height > coverBounds.top &&
      y < coverBounds.bottom
    ) {
      return source
    }
  }

  return (
    <>
      <GraphEdges
        achievements={achievements}
        positions={graph.positions}
        size={graph.size}
        line={line}
        lineOrigins={graph.lineOrigins}
        prerequisiteTargetIds={prerequisiteTargetIds}
        selectedAchievementId={selectedAchievementId}
      />
      {Array.from(graph.lineOrigins.values(), ({ line: origin, position, firstCheckpointId }) => {
        const id: GraphNodeId = `line-${origin.id}`
        const bounds = { ...position, width: lineOriginWidth, height: lineOriginHeight }
        const coverUrl = visibleCover(origin.coverUrl, bounds)
        const first = firstCheckpointId === undefined ? undefined : graph.achievementsById.get(firstCheckpointId)
        const canAddFirst = !first && achievements.length > 0
        const emptyCaption = canAddFirst ? "Add first checkpoint" : "Empty line"
        const label = canAddFirst ? `Add first checkpoint to ${origin.name} line` : `Edit ${origin.name} line`

        return (
          <button
            key={id}
            type="button"
            className="achievement-graph-line-origin"
            data-line-id={origin.id}
            data-graph-node={id}
            aria-label={first ? `${label}. First checkpoint: ${first.name}` : label}
            title={first ? `${label} · Starts at ${first.name}` : label}
            aria-pressed={editingLineId === origin.id}
            tabIndex={tabStop === id ? 0 : -1}
            style={{ left: position.x, top: position.y, width: lineOriginWidth, height: lineOriginHeight }}
            onClick={() => onEditLine(origin.id, canAddFirst ? "checkpoints" : undefined)}
            onKeyDown={(event) => onNodeKeyDown(event, bounds)}
            onFocus={(event) => {
              if (event.currentTarget.matches(":focus-visible")) {
                onNodeFocus(id, bounds)
              }
            }}
          >
            <span className="achievement-graph-line-logo" aria-hidden="true">
              <Route size={24} />
              {coverUrl && <GraphCover key={coverUrl} source={coverUrl} availability={coverAvailability} />}
            </span>
            <span className="min-w-0">
              <span className="achievement-graph-line-name">{origin.name}</span>
              <span className="achievement-graph-line-caption">{first ? "Line start" : emptyCaption}</span>
            </span>
          </button>
        )
      })}
      {Array.from(graph.positions, ([id, position]) => {
        const achievement = graph.achievementsById.get(id)

        if (!achievement) {
          return null
        }

        return (
          <AchievementNode
            key={id}
            achievement={achievement}
            position={position}
            checkpoint={checkpointNumbers.get(id)}
            checkpointLineName={line?.name}
            scopedCheckpoint={Boolean(prerequisiteTargetIds?.has(id))}
            selected={picked?.has(id) ?? id === selectedAchievementId}
            neighbor={selectedNeighbors.get(id)}
            pickingAchievement={pickingAchievement}
            disabled={id === excludedId}
            tabbable={id === tabStop}
            coverUrl={visibleCover(achievement.coverUrl, position)}
            coverAvailability={coverAvailability}
            onSelectAchievement={onSelectAchievement}
            onNodeFocus={onNodeFocus}
            onNodeKeyDown={onNodeKeyDown}
          />
        )
      })}
    </>
  )
})

interface AchievementNodeProps {
  achievement: GraphAchievement
  position: Point
  checkpoint?: number
  scopedCheckpoint: boolean
  checkpointLineName?: string
  selected: boolean
  neighbor?: GraphNeighbor
  pickingAchievement?: GraphPickKind
  disabled: boolean
  tabbable: boolean
  coverUrl?: string
  coverAvailability: Map<string, boolean>
  onSelectAchievement: (id: number) => void
  onNodeFocus: (id: number, position: Point) => void
  onNodeKeyDown: (event: KeyboardEvent<HTMLButtonElement>, position: Point) => void
}

const AchievementNode = memo(function AchievementGraphNode({
  achievement,
  position,
  checkpoint,
  checkpointLineName,
  scopedCheckpoint,
  selected,
  neighbor,
  pickingAchievement,
  disabled,
  tabbable,
  coverUrl,
  coverAvailability,
  onSelectAchievement,
  onNodeFocus,
  onNodeKeyDown,
}: AchievementNodeProps) {
  const color = Number(achievement.color)
  const milestone = achievement.requirementType === "Milestone"
  const Icon = achievement.requirementType ? requirementIcons[achievement.requirementType] : Trophy
  const label = achievement.requirementLabel ?? "Achievement"
  const qualifier = scopedCheckpoint ? undefined : achievement.nameQualifier
  const caption = [qualifier, achievement.badgeLabel].find(Boolean) ?? label
  const groupCount = achievement.prerequisiteGroups.length
  const groups = `${groupCount} prerequisite ${groupCount === 1 ? "group" : "groups"}`
  const accessibleLabel = [
    achievement.name,
    achievement.nameQualifier,
    label,
    achievement.hidden && "Hidden until earned",
    checkpoint !== undefined && `Checkpoint ${checkpoint} in ${checkpointLineName}`,
    groups,
    neighbor,
  ]
    .filter(Boolean)
    .join(", ")

  return (
    <button
      type="button"
      className="achievement-graph-node"
      aria-label={accessibleLabel}
      aria-pressed={disabled ? undefined : selected}
      data-achievement-id={achievement.id}
      data-graph-node={achievement.id}
      data-milestone={milestone}
      data-neighbor={neighbor === "Adjacent checkpoint" ? "checkpoint" : neighbor && "prerequisite"}
      data-picking={Boolean(pickingAchievement)}
      data-selected={selected}
      disabled={disabled}
      tabIndex={tabbable ? 0 : -1}
      title={accessibleLabel}
      style={
        {
          left: position.x,
          top: position.y,
          width: nodeWidth,
          height: nodeHeight,
          "--achievement-color": Number.isInteger(color) ? decimalToHex(color) : undefined,
          "--graph-emblem-size": `${achievementEmblemSize}px`,
        } as CSSProperties
      }
      onClick={() => onSelectAchievement(achievement.id)}
      onKeyDown={(event) => onNodeKeyDown(event, position)}
      onFocus={(event) => {
        if (event.currentTarget.matches(":focus-visible")) {
          onNodeFocus(achievement.id, position)
        }
      }}
    >
      <span className="achievement-graph-emblem" aria-hidden="true">
        <span className="achievement-graph-emblem-rim">
          <span className="achievement-graph-emblem-face">
            <Icon className="size-5" strokeWidth={1.75} />
          </span>
        </span>
        {coverUrl && <GraphCover key={coverUrl} source={coverUrl} availability={coverAvailability} />}
        {achievement.hidden && (
          <span className="achievement-graph-hidden">
            <EyeOff className="size-2.5" />
          </span>
        )}
        {checkpoint !== undefined && <span className="achievement-graph-checkpoint">{checkpoint}</span>}
      </span>
      <span className="achievement-graph-node-name">{achievement.name}</span>
      <span className="achievement-graph-node-qualifier">{caption}</span>
    </button>
  )
})

function GraphCover({ source, availability }: { source: string; availability: Map<string, boolean> }) {
  const [status, setStatus] = useState(() => (availability.get(source) === false ? "failed" : "loading"))

  function showFallback() {
    availability.set(source, false)
    setStatus("failed")
  }

  if (status === "failed") {
    return null
  }

  return (
    <img
      src={source}
      alt=""
      className="achievement-graph-emblem-cover"
      data-loaded={status === "loaded"}
      draggable={false}
      loading="lazy"
      decoding="async"
      onLoad={async ({ currentTarget }) => {
        try {
          await currentTarget.decode()
          availability.set(source, true)
          setStatus("loaded")
        } catch {
          if (currentTarget.isConnected) {
            showFallback()
          }
        }
      }}
      onError={showFallback}
    />
  )
}
