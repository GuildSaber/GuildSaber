import { memo, useMemo, useState, type KeyboardEvent } from "react"
import { isDefined } from "remeda"
import type {
  GraphNodeId,
  ViewportNode,
} from "@/features/achievement-editor/graph/graphViewport"
import { Button } from "@/components/ui/button"
import {
  AchievementEmblem,
  LineEmblem,
} from "@/features/achievement-editor/components/AchievementEmblem"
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
import { cn } from "@/lib/utils"

export type GraphPickKind = "prerequisite" | "checkpoint"

type GraphNeighbor =
  | "Prerequisite of selected achievement"
  | "Depends on selected achievement"
  | "Adjacent checkpoint"

interface CoverBounds {
  loadCovers: boolean
  left: number
  top: number
  right: number
  bottom: number
}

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
  onNodeKeyDown: (
    event: KeyboardEvent<HTMLButtonElement>,
    position: ViewportNode,
  ) => void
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
  const checkpointNumbers = useMemo(
    () => new Map(line?.achievementIds.map((id, index) => [id, index + 1])),
    [line],
  )

  const [coverAvailability] = useState(() => new Map<string, boolean>())

  const selectedNeighbors = useMemo(() => {
    const neighbors = new Map<number, GraphNeighbor>()

    if (
      selectedAchievementId === null ||
      !graph.positions.has(selectedAchievementId)
    ) {
      return neighbors
    }

    const checkpoint = checkpointNumbers.get(selectedAchievementId)

    if (line && isDefined(checkpoint)) {
      const previous =
        checkpoint > 1 ? line.achievementIds.at(checkpoint - 2) : undefined
      const next = line.achievementIds.at(checkpoint)

      for (const id of [previous, next]) {
        if (isDefined(id)) {
          neighbors.set(id, "Adjacent checkpoint")
        }
      }
    }

    if (
      !prerequisiteTargetIds ||
      prerequisiteTargetIds.has(selectedAchievementId)
    ) {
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
          ?.prerequisiteGroups.some(({ achievementIds }) =>
            achievementIds.includes(selectedAchievementId),
          )
      ) {
        neighbors.set(id, "Depends on selected achievement")
      }
    }

    neighbors.delete(selectedAchievementId)

    return neighbors
  }, [
    graph,
    line,
    checkpointNumbers,
    prerequisiteTargetIds,
    selectedAchievementId,
  ])

  function visibleCover(
    source: string | undefined,
    { x, y, width = nodeWidth, height = nodeHeight }: ViewportNode,
  ) {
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
      {Array.from(
        graph.lineOrigins.values(),
        ({ line: origin, position, firstCheckpointId }) => {
          const id: GraphNodeId = `line-${origin.id}`
          const bounds = {
            ...position,
            width: lineOriginWidth,
            height: lineOriginHeight,
          }
          const coverUrl = visibleCover(origin.coverUrl, bounds)
          const first = isDefined(firstCheckpointId)
            ? graph.achievementsById.get(firstCheckpointId)
            : undefined

          const canAddFirst = !first && achievements.length > 0

          const emptyCaption = canAddFirst
            ? "Add first checkpoint"
            : "Empty line"
          const label = canAddFirst
            ? `Add first checkpoint to “${origin.name}”`
            : `Edit line “${origin.name}”`

          return (
            <Button
              key={id}
              type="button"
              variant="ghost"
              className="pointer-events-auto absolute justify-start rounded-lg border border-graph-line/50 bg-card px-2 py-1.5 text-left whitespace-normal transition-colors select-none hover:border-graph-line hover:bg-graph-line/10 aria-pressed:border-graph-line aria-pressed:bg-graph-line/15 dark:hover:bg-graph-line/15"
              data-line-id={origin.id}
              data-graph-node={id}
              aria-label={
                first ? `${label}. First checkpoint: ${first.name}` : label
              }
              title={first ? `${label} (starts at ${first.name})` : label}
              aria-pressed={editingLineId === origin.id}
              tabIndex={tabStop === id ? 0 : -1}
              style={{
                left: position.x,
                top: position.y,
                width: lineOriginWidth,
                height: lineOriginHeight,
              }}
              onClick={() =>
                onEditLine(origin.id, canAddFirst ? "checkpoints" : undefined)
              }
              onKeyDown={(event) => onNodeKeyDown(event, bounds)}
              onFocus={(event) => {
                if (event.currentTarget.matches(":focus-visible")) {
                  onNodeFocus(id, bounds)
                }
              }}
            >
              <LineEmblem
                coverUrl={coverUrl}
                coverAvailability={coverAvailability}
              />
              <span className="min-w-0">
                <span className="line-clamp-2 text-sm leading-4 font-semibold wrap-anywhere">
                  {origin.name}
                </span>
                <span className="mt-0.5 block text-[11px] leading-tight text-graph-line">
                  {first ? "Line start" : emptyCaption}
                </span>
              </span>
            </Button>
          )
        },
      )}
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
  onNodeKeyDown: (
    event: KeyboardEvent<HTMLButtonElement>,
    position: Point,
  ) => void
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
    achievement.excludeFromRankedMaps && "Hidden on ranked maps",
    isDefined(checkpoint) &&
      `Checkpoint ${checkpoint} in ${checkpointLineName}`,
    groups,
    neighbor,
  ]
    .filter(Boolean)
    .join(", ")

  return (
    <Button
      type="button"
      variant="ghost"
      className={cn(
        "pointer-events-auto absolute flex-col justify-between gap-0 rounded-lg px-1 py-0 text-center whitespace-normal transition-colors select-none hover:z-10 hover:bg-primary/10 focus-visible:z-20 dark:hover:bg-primary/10",
        pickingAchievement &&
          !disabled &&
          "outline-1 outline-primary outline-dashed",
        selected && "z-10 bg-primary/10",
        pickingAchievement && selected && "outline-2 outline-solid",
      )}
      aria-label={accessibleLabel}
      aria-pressed={disabled ? undefined : selected}
      data-achievement-id={achievement.id}
      data-graph-node={achievement.id}
      disabled={disabled}
      tabIndex={tabbable ? 0 : -1}
      title={accessibleLabel}
      style={{
        left: position.x,
        top: position.y,
        width: nodeWidth,
        height: nodeHeight,
      }}
      onClick={() => onSelectAchievement(achievement.id)}
      onKeyDown={(event) => onNodeKeyDown(event, position)}
      onFocus={(event) => {
        if (event.currentTarget.matches(":focus-visible")) {
          onNodeFocus(achievement.id, position)
        }
      }}
    >
      <AchievementEmblem
        achievement={achievement}
        checkpoint={checkpoint}
        coverUrl={coverUrl}
        coverAvailability={coverAvailability}
        size={achievementEmblemSize}
        className={cn(
          "rounded-full ring-offset-1 ring-offset-background",
          neighbor && "ring-2 ring-graph-prerequisite",
          neighbor === "Adjacent checkpoint" && "ring-graph-line",
          selected && "ring-2 ring-primary",
        )}
      />
      <span className="mt-1 line-clamp-2 max-w-full flex-none text-sm leading-[15px] font-semibold wrap-anywhere">
        {achievement.name}
      </span>
      <span className="max-w-full flex-none truncate text-xs leading-3.5 text-muted-foreground">
        {caption}
      </span>
    </Button>
  )
})
