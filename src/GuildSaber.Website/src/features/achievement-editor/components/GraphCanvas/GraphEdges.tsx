import {
  gateHeight,
  lineOriginHeight,
  lineOriginWidth,
  nodeBottomAnchor,
  nodeHeight,
  nodeTopAnchor,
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
  checkpointPath,
  prerequisitePath,
  type RoutingObstacle,
} from "@/features/achievement-editor/graph/graphRouting"
import { Fragment, memo, useId } from "react"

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
  const checkpointArrow = useId()
  const lineOriginArrow = useId()
  const steps = [...new Set(line?.achievementIds)].filter((id) => positions.has(id))

  const targets = achievements.flatMap((achievement) => {
    const target = positions.get(achievement.id)
    const groups = achievement.prerequisiteGroups

    if (!target || !groups.length || (prerequisiteTargetIds && !prerequisiteTargetIds.has(achievement.id))) {
      return []
    }

    const singleSourceId = singlePrerequisiteId(groups)
    const singleSource = singleSourceId === undefined ? undefined : positions.get(singleSourceId)
    const gates = singleSource ? [] : prerequisiteGates(target, groups)

    return [{ achievement, target, singleSource, singleSourceId, gates }]
  })
  const targetsById = new Map(targets.map((target) => [target.achievement.id, target]))
  const obstacles: RoutingObstacle[] = [
    ...Array.from(positions.values(), (position) => ({ ...position, width: nodeWidth, height: nodeHeight })),
    ...Array.from(lineOrigins.values(), ({ position }) => ({
      ...position,
      width: lineOriginWidth,
      height: lineOriginHeight,
    })),
  ]
  for (const { target, gates } of targets) {
    for (const gate of gates) {
      obstacles.push({ x: gate.x - gate.width / 2, y: gate.y - gateHeight / 2, width: gate.width, height: gateHeight })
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

  function dependsOn(targetId: number, sourceId: number) {
    return Boolean(
      targetsById
        .get(targetId)
        ?.achievement.prerequisiteGroups.some((group) => group.achievementIds.includes(sourceId)),
    )
  }

  return (
    <>
      <svg
        aria-hidden="true"
        className="achievement-graph-edges absolute inset-0 overflow-visible"
        width={size.width}
        height={size.height}
      >
        <defs>
          <marker
            id={prerequisiteArrow}
            viewBox="0 0 8 8"
            markerWidth="9"
            markerHeight="9"
            markerUnits="userSpaceOnUse"
            refX="7"
            refY="4"
            orient="auto"
          >
            <path className="achievement-graph-arrow" d="M 0 0 L 8 4 L 0 8 Z" />
          </marker>
          <marker
            id={checkpointArrow}
            viewBox="0 0 8 8"
            markerWidth="8"
            markerHeight="8"
            markerUnits="userSpaceOnUse"
            refX="6"
            refY="4"
            orient="auto"
          >
            <path className="achievement-graph-line-arrow" d="M 0 0 L 8 4 L 0 8 Z" />
          </marker>
          <marker
            id={lineOriginArrow}
            viewBox="0 0 8 8"
            markerWidth="12"
            markerHeight="12"
            markerUnits="userSpaceOnUse"
            refX="7"
            refY="4"
            orient="auto"
          >
            <path className="achievement-graph-line-arrow" d="M 0 0 L 8 4 L 0 8 Z" />
          </marker>
        </defs>

        {steps.slice(1).map((id, index) => {
          const startId = steps[index]
          const start = positions.get(startId)
          const end = positions.get(id)

          if (!start || !end) {
            return null
          }

          return (
            <path
              key={id}
              className="achievement-graph-line"
              data-adjacent={selectedAchievementId === startId || selectedAchievementId === id}
              d={checkpointPath(start, end, {
                pairedWithPrerequisite: dependsOn(id, startId) || dependsOn(startId, id),
                gates: targetsById.get(id)?.gates,
                obstacles,
              })}
              markerEnd={`url(#${checkpointArrow})`}
            />
          )
        })}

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
        {Array.from(lineOrigins.values(), ({ line: originLine, firstCheckpointId, path }) =>
          path ? (
            <path
              key={originLine.id}
              className="achievement-graph-line-origin-edge"
              data-selected={line?.id === originLine.id}
              data-adjacent={selectedAchievementId === firstCheckpointId}
              d={path}
              fill="none"
              stroke="var(--graph-line)"
              strokeWidth={3}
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
          (selectedAchievementId !== null && group.achievementIds.includes(selectedAchievementId))

        return (
          <Fragment key={achievement.id}>
            {gates.length > 1 && (
              <span
                aria-hidden="true"
                className="achievement-graph-gate achievement-graph-conjunction"
                data-adjacent={achievement.prerequisiteGroups.some(isAdjacent)}
                style={{ left: anchor.x, top: anchor.y + conjunctionOffset, width: conjunctionWidth }}
              >
                AND
              </span>
            )}
            {gates.map(({ group, label, width, x, y }, index) => (
              <span
                aria-hidden="true"
                key={`${group.id ?? "new"}-${index}`}
                className="achievement-graph-gate"
                data-adjacent={isAdjacent(group)}
                style={{ left: x, top: y, width }}
              >
                {label}
              </span>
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
  const adjacent =
    selectedAchievementId === achievement.id ||
    (selectedAchievementId !== null && groups.some((group) => group.achievementIds.includes(selectedAchievementId)))

  function sourceRoute(id: number, bendFraction = 0.5) {
    return {
      targetX: anchor.x,
      fromLineSide: Boolean(prerequisiteTargetIds && !prerequisiteTargetIds.has(id)),
      bendFraction,
      obstacles,
    }
  }

  if (singleSource && singleSourceId !== undefined) {
    return (
      <g className="achievement-graph-prerequisites" data-adjacent={adjacent}>
        <path
          d={prerequisitePath(nodeTopAnchor(singleSource), end, sourceRoute(singleSourceId))}
          markerEnd={`url(#${arrow})`}
        />
      </g>
    )
  }

  return (
    <g className="achievement-graph-prerequisites" data-adjacent={adjacent}>
      <path d={`M ${join.x} ${joinY - halfJunction} V ${end.y}`} markerEnd={`url(#${arrow})`} />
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
                <path key={id} d={prerequisitePath(nodeTopAnchor(start), gateStart, sourceRoute(id, bendFraction))} />
              )
            })}
            <path d={prerequisitePath(gateEnd, join)} />
          </g>
        )
      })}
    </g>
  )
}
