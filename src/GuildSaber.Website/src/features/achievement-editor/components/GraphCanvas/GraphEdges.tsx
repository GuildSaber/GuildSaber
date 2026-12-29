import { Fragment, memo, useId } from "react"
import { isDefined } from "remeda"
import { Badge } from "@/components/ui/badge"
import {
  gateHeight,
  lineOriginHeight,
  lineOriginWidth,
  nodeBottomAnchor,
  nodeHeight,
  nodeWidth,
  prerequisiteGates,
  singlePrerequisiteId,
  type GraphAchievement,
  type GraphAchievementLine,
  type GraphLayout,
  type GraphPrerequisiteGroup,
  type Point,
  type Size,
} from "@/features/achievement-editor/graph/graphLayout"
import {
  prerequisitePath,
  type RoutingObstacle,
} from "@/features/achievement-editor/graph/graphRouting"
import { cn } from "@/lib/utils"

interface GraphEdgesProps {
  achievements: readonly GraphAchievement[]
  positions: ReadonlyMap<number, Point>
  size: Size
  line?: GraphAchievementLine
  lineOrigins: GraphLayout["lineOrigins"]
  prerequisiteTargetIds?: ReadonlySet<number>
  selectedAchievementId: number | null
}

const conjunctionOffset = 26
const conjunctionWidth = 34
const conjunctionHeight = 18
const gateClass =
  "absolute -translate-x-1/2 -translate-y-1/2 rounded-md border-graph-prerequisite bg-card p-0 font-semibold data-[adjacent=true]:ring-1 data-[adjacent=true]:ring-graph-prerequisite"

function nodeTopAnchor(position: Point): Point {
  return { x: position.x + nodeWidth / 2, y: position.y }
}

function ArrowMarker({
  id,
  size,
  className,
}: {
  id: string
  size: number
  className: string
}) {
  return (
    <marker
      id={id}
      viewBox="0 0 8 8"
      markerWidth={size}
      markerHeight={size}
      markerUnits="userSpaceOnUse"
      refX="7"
      refY="4"
      orient="auto"
    >
      <path className={className} d="M 0 0 L 8 4 L 0 8 Z" />
    </marker>
  )
}

export const GraphEdges = memo(function AchievementGraphEdges({
  achievements,
  positions,
  size,
  line,
  lineOrigins,
  prerequisiteTargetIds,
  selectedAchievementId,
}: GraphEdgesProps) {
  const prerequisiteArrow = useId()
  const lineOriginArrow = useId()

  const targets = achievements.flatMap((achievement) => {
    const target = positions.get(achievement.id)
    const groups = achievement.prerequisiteGroups

    if (
      !target ||
      !groups.length ||
      (prerequisiteTargetIds && !prerequisiteTargetIds.has(achievement.id))
    ) {
      return []
    }

    const singleSourceId = singlePrerequisiteId(groups)
    const singleSource = isDefined(singleSourceId)
      ? positions.get(singleSourceId)
      : undefined
    const gates = singleSource ? [] : prerequisiteGates(target, groups)

    return [{ achievement, target, singleSource, singleSourceId, gates }]
  })
  const obstacles: RoutingObstacle[] = [
    ...Array.from(positions.values(), (position) => ({
      ...position,
      width: nodeWidth,
      height: nodeHeight,
    })),
    ...Array.from(lineOrigins.values(), ({ position }) => ({
      ...position,
      width: lineOriginWidth,
      height: lineOriginHeight,
    })),
  ]

  for (const { target, gates } of targets) {
    for (const gate of gates) {
      obstacles.push({
        x: gate.x - gate.width / 2,
        y: gate.y - gateHeight / 2,
        width: gate.width,
        height: gateHeight,
      })
    }

    if (gates.length > 1) {
      const anchor = nodeBottomAnchor(target)
      obstacles.push({
        x: anchor.x - conjunctionWidth / 2,
        y: anchor.y + conjunctionOffset - conjunctionHeight / 2,
        width: conjunctionWidth,
        height: conjunctionHeight,
      })
    }
  }

  return (
    <>
      <svg
        aria-hidden="true"
        className="pointer-events-none absolute inset-0 overflow-visible"
        width={size.width}
        height={size.height}
      >
        <defs>
          <ArrowMarker
            id={prerequisiteArrow}
            size={9}
            className="fill-graph-prerequisite"
          />
          <ArrowMarker
            id={lineOriginArrow}
            size={12}
            className="fill-graph-line"
          />
        </defs>

        {targets.map((target) => (
          <PrerequisiteEdges
            key={target.achievement.id}
            {...target}
            positions={positions}
            obstacles={obstacles}
            prerequisiteTargetIds={prerequisiteTargetIds}
            selectedAchievementId={selectedAchievementId}
            arrow={prerequisiteArrow}
          />
        ))}
        {Array.from(
          lineOrigins.values(),
          ({ line: originLine, firstCheckpointId, path }) =>
            path ? (
              <path
                key={originLine.id}
                className={cn(
                  "fill-none stroke-graph-line",
                  line?.id === originLine.id ||
                    selectedAchievementId === firstCheckpointId
                    ? "stroke-[3.5]"
                    : "stroke-3 opacity-80",
                )}
                d={path}
                strokeLinejoin="round"
                markerEnd={`url(#${lineOriginArrow})`}
              />
            ) : null,
        )}
      </svg>
      {targets.map(({ achievement, target, gates }) => {
        if (!gates.length) {
          return null
        }

        const anchor = nodeBottomAnchor(target)
        const isAdjacent = (group: GraphPrerequisiteGroup) =>
          selectedAchievementId === achievement.id ||
          (selectedAchievementId !== null &&
            group.achievementIds.includes(selectedAchievementId))

        return (
          <Fragment key={achievement.id}>
            {gates.length > 1 && (
              <Badge
                aria-hidden="true"
                variant="outline"
                className={cn(gateClass, "text-[10px]")}
                data-adjacent={achievement.prerequisiteGroups.some(isAdjacent)}
                style={{
                  left: anchor.x,
                  top: anchor.y + conjunctionOffset,
                  width: conjunctionWidth,
                  height: conjunctionHeight,
                }}
              >
                AND
              </Badge>
            )}
            {gates.map(({ group, label, width, x, y }, index) => (
              <Badge
                aria-hidden="true"
                key={`${group.id ?? "new"}-${index}`}
                variant="outline"
                className={cn(gateClass, "text-sm")}
                data-adjacent={isAdjacent(group)}
                style={{ left: x, top: y, width, height: gateHeight }}
              >
                {label}
              </Badge>
            ))}
          </Fragment>
        )
      })}
    </>
  )
})

interface PrerequisiteEdgesProps {
  singleSource?: Point
  singleSourceId?: number
  gates: Array<Point & { group: GraphPrerequisiteGroup; width: number }>
  achievement: GraphAchievement
  target: Point
  positions: ReadonlyMap<number, Point>
  obstacles: readonly RoutingObstacle[]
  prerequisiteTargetIds?: ReadonlySet<number>
  selectedAchievementId: number | null
  arrow: string
}

function PrerequisiteEdges({
  achievement,
  target,
  singleSource,
  singleSourceId,
  gates,
  positions,
  obstacles,
  prerequisiteTargetIds,
  selectedAchievementId,
  arrow,
}: PrerequisiteEdgesProps) {
  const groups = achievement.prerequisiteGroups
  const anchor = nodeBottomAnchor(target)
  const end = { x: anchor.x, y: anchor.y + 3 }
  const joinY = anchor.y + conjunctionOffset
  const halfJunction = gates.length > 1 ? conjunctionHeight / 2 : 0
  const join = { x: anchor.x, y: joinY + halfJunction }

  const isAdjacent =
    selectedAchievementId === achievement.id ||
    (selectedAchievementId !== null &&
      groups.some((group) =>
        group.achievementIds.includes(selectedAchievementId),
      ))

  const edgeClass = cn(
    "fill-none stroke-graph-prerequisite",
    isAdjacent ? "stroke-[2.5]" : "stroke-[1.5] opacity-75",
  )

  function sourceRoute(id: number, bendFraction = 0.5) {
    return {
      targetX: anchor.x,
      fromLineSide: Boolean(
        prerequisiteTargetIds && !prerequisiteTargetIds.has(id),
      ),
      bendFraction,
      obstacles,
    }
  }

  if (singleSource && isDefined(singleSourceId)) {
    return (
      <path
        className={edgeClass}
        d={prerequisitePath(
          nodeTopAnchor(singleSource),
          end,
          sourceRoute(singleSourceId),
        )}
        markerEnd={`url(#${arrow})`}
      />
    )
  }

  return (
    <g className={edgeClass}>
      <path
        d={`M ${join.x} ${joinY - halfJunction} V ${end.y}`}
        markerEnd={`url(#${arrow})`}
      />
      {gates.map(({ group, x, y }, index) => {
        const gateStart = { x, y: y + gateHeight / 2 }
        const gateEnd = { x, y: y - gateHeight / 2 }
        // Give each group's incoming branches their own horizontal track in the gap.
        const bendFraction = 0.15 + (0.7 * (index + 1)) / (gates.length + 1)

        return (
          <g key={`${group.id ?? "new"}-${index}`}>
            {[...new Set(group.achievementIds)].map((id) => {
              const start = positions.get(id)

              if (!start) {
                return null
              }

              return (
                <path
                  key={id}
                  d={prerequisitePath(
                    nodeTopAnchor(start),
                    gateStart,
                    sourceRoute(id, bendFraction),
                  )}
                />
              )
            })}
            <path d={prerequisitePath(gateEnd, join)} />
          </g>
        )
      })}
    </g>
  )
}
