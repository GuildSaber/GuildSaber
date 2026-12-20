import type { Requirement } from "@/client/types.gen"
import { arrangeAchievementGraph } from "@/features/achievement-editor/graph/graphPlacement"

export interface GraphPrerequisiteGroup {
  id?: number
  requiredCount: number | string
  achievementIds: readonly number[]
}

export interface GraphAchievement {
  id: number
  name: string
  nameQualifier?: string
  coverUrl?: string
  color?: number | string
  hidden?: boolean
  excludeFromRankedMaps?: boolean
  requirementType?: Requirement["type"]
  requirementLabel?: string
  badgeLabel?: string
  prerequisiteGroups: readonly GraphPrerequisiteGroup[]
}

export interface GraphAchievementLine {
  id: number | "draft"
  name: string
  coverUrl?: string
  achievementIds: readonly number[]
}

export interface Point {
  x: number
  y: number
}

export interface Size {
  width: number
  height: number
}

export interface GraphLayout {
  checkpointIds?: ReadonlySet<number>
  achievementsById: ReadonlyMap<number, GraphAchievement>
  positions: ReadonlyMap<number, Point>
  lineOrigins: ReadonlyMap<GraphAchievementLine["id"], GraphLineOrigin>
  size: Size
}

export interface GraphLineOrigin {
  line: GraphAchievementLine
  position: Point
  firstCheckpointId?: number
  path?: string
}

export const nodeWidth = 144

export const nodeHeight = 96

export const achievementEmblemSize = 48

export const lineOriginWidth = 168

export const lineOriginHeight = 64

export const gateHeight = 28

export const graphPadding = 72

export const simpleRowPitch = 148

const gatedRowPitch = 204
const gridRowPitch = 136
const gateGap = 12
const gateOffset = 56
const linePrerequisiteOffset = 152
const lineGatedPrerequisiteOffset = 188
const lineSidePitch = 192
const lineSideRowPitch = 148
const sideNodesPerRow = 4
const lineOriginGap = 20
const lineOriginDrop = 34

export function layoutGraph(
  achievements: readonly GraphAchievement[],
  compact: boolean,
  lines: readonly GraphAchievementLine[],
): GraphLayout {
  const horizontalGap = compact ? 8 : 56
  const ordered = [...achievements].sort((left, right) => left.id - right.id)
  const achievementsById = new Map(
    ordered.map((achievement) => [achievement.id, achievement]),
  )
  const { ranks, tracks } = arrangeAchievementGraph(ordered, lines)
  const positions = new Map<number, Point>()
  const gatedRanks = new Set<number>()
  const widths = new Map<number, number>()

  for (const achievement of ordered) {
    const rank = ranks.get(achievement.id)

    if (
      rank !== undefined &&
      hasPrerequisiteGates(achievement.prerequisiteGroups, achievementsById)
    ) {
      gatedRanks.add(rank)
    }

    widths.set(
      achievement.id,
      Math.max(
        nodeWidth,
        prerequisiteGroupsWidth(achievement.prerequisiteGroups),
      ),
    )
  }

  const rows = new Map<number, number>()
  const rowRanks = [...new Set(ranks.values())].sort(
    (left, right) => right - left,
  )
  let y = graphPadding

  for (const rank of rowRanks) {
    rows.set(rank, y)
    y += gatedRanks.has(rank) ? gatedRowPitch : simpleRowPitch
  }

  // The graph picker also offers achievements with no edges, in a compact grid below the paths.
  const isolated = ordered.filter(({ id }) => !ranks.has(id))
  const columns = Math.min(
    5,
    isolated.length,
    Math.ceil(Math.sqrt(isolated.length * 1.65)),
  )
  const gridWidth = columns * (nodeWidth + horizontalGap) - horizontalGap
  const trackWidths = tracks.map((ids) =>
    Math.max(nodeWidth, ...ids.map((id) => widths.get(id) ?? nodeWidth)),
  )
  const trackWidth = trackWidths.reduce(
    (sum, width) => sum + width + horizontalGap,
    -horizontalGap,
  )
  const contentWidth = Math.max(0, gridWidth, trackWidth)
  let x = graphPadding + (contentWidth - trackWidth) / 2

  for (const [index, ids] of tracks.entries()) {
    const width = trackWidths[index]

    for (const id of ids) {
      positions.set(id, {
        x: x + (width - nodeWidth) / 2,
        y: rows.get(ranks.get(id) ?? 0) ?? graphPadding,
      })
    }

    x += width + horizontalGap
  }

  const lowest = rowRanks.at(-1)
  let bottom = graphPadding

  if (lowest !== undefined) {
    bottom =
      (rows.get(lowest) ?? graphPadding) +
      nodeHeight +
      (gatedRanks.has(lowest) ? gateOffset + gateHeight / 2 : 0)
  }

  const gridTop = bottom + (ranks.size ? 72 : 0)

  for (const [index, achievement] of isolated.entries()) {
    const column = index % columns
    const rowWidth =
      Math.min(columns, isolated.length - index + column) *
        (nodeWidth + horizontalGap) -
      horizontalGap
    const position = {
      x:
        graphPadding +
        (contentWidth - rowWidth) / 2 +
        column * (nodeWidth + horizontalGap),
      y: gridTop + Math.floor(index / columns) * gridRowPitch,
    }
    positions.set(achievement.id, position)
    bottom = position.y + nodeHeight
  }

  return {
    achievementsById,
    positions,
    lineOrigins: new Map(),
    size: {
      width: graphPadding * 2 + contentWidth,
      height: bottom + graphPadding,
    },
  }
}

function sideLineOrigin(
  line: GraphAchievementLine,
  {
    id: firstCheckpointId,
    position: checkpoint,
  }: { id: number; position: Point },
  width: number,
): GraphLineOrigin {
  const center = checkpoint.x + nodeWidth / 2
  const position = {
    x: center + width / 2 + lineOriginGap,
    y: checkpoint.y + lineOriginDrop,
  }
  const startX = position.x
  const startY = position.y + lineOriginHeight / 2
  const elbowX = startX - lineOriginGap / 2
  // Side entry stays above prerequisite paths and below the checkpoint and visibility badges.
  const endX = center + achievementEmblemSize / 2 + 3
  const endY = checkpoint.y + 36

  return {
    line,
    position,
    firstCheckpointId,
    path: `M ${startX} ${startY} H ${elbowX} V ${endY} H ${endX}`,
  }
}

function belowLineOrigin(
  line: GraphAchievementLine,
  { id, position: checkpoint }: { id: number; position: Point },
) {
  const anchor = nodeBottomAnchor(checkpoint)
  const position = { x: anchor.x - lineOriginWidth / 2, y: anchor.y + 44 }

  return {
    line,
    position,
    firstCheckpointId: id,
    path: `M ${anchor.x} ${position.y} V ${anchor.y + 3}`,
  }
}

export function layoutAchievementLine(
  achievementsById: ReadonlyMap<number, GraphAchievement>,
  line: GraphAchievementLine,
): GraphLayout {
  const checkpoints = [...new Set(line.achievementIds)]
    .map((id) => achievementsById.get(id))
    .filter((achievement) => achievement !== undefined)
  const checkpointIds = new Set(checkpoints.map(({ id }) => id))
  const assigned = new Set(checkpointIds)
  const steps = checkpoints.map((achievement) => {
    const sources: number[] = []

    for (const group of achievement.prerequisiteGroups) {
      for (const id of group.achievementIds) {
        if (!assigned.has(id) && achievementsById.has(id)) {
          sources.push(id)
          assigned.add(id)
        }
      }
    }

    return { achievement, sources }
  })
  const groupWidth = Math.max(
    nodeWidth,
    ...checkpoints.map(({ prerequisiteGroups }) =>
      prerequisiteGroupsWidth(prerequisiteGroups),
    ),
  )
  const sideOffset = Math.max(220, groupWidth / 2 + nodeWidth / 2 + 68)
  const mostSources = Math.max(0, ...steps.map(({ sources }) => sources.length))
  const leftSpace =
    mostSources === 0 ? 0 : sideOffset + (mostSources > 2 ? lineSidePitch : 0)
  const rightSpace =
    mostSources < 2 ? 0 : sideOffset + (mostSources > 3 ? lineSidePitch : 0)
  const first = checkpoints.at(0)
  const hasSideOrigin = Boolean(first?.prerequisiteGroups.length)
  const originInset = hasSideOrigin ? 0 : (lineOriginWidth - nodeWidth) / 2
  const checkpointX =
    graphPadding +
    Math.max(leftSpace, (groupWidth - nodeWidth) / 2, originInset)
  const positions = new Map<number, Point>()
  const sourcePositions = new Map<number, Point>()
  let y = graphPadding
  let bottom = graphPadding

  for (let index = steps.length - 1; index >= 0; index -= 1) {
    const { achievement, sources } = steps[index]
    positions.set(achievement.id, { x: checkpointX, y })
    const lastSourceRow = Math.max(
      0,
      Math.ceil(sources.length / sideNodesPerRow) - 1,
    )
    const hasGates = hasPrerequisiteGates(
      achievement.prerequisiteGroups,
      achievementsById,
    )
    const gateRoom = hasGates ? gateOffset + gateHeight / 2 : 0
    const sourceOffset = hasGates
      ? lineGatedPrerequisiteOffset
      : linePrerequisiteOffset
    bottom = Math.max(bottom, y + nodeHeight + gateRoom)

    for (const [sourceIndex, id] of sources.entries()) {
      const side = sourceIndex % 2 ? 1 : -1
      const lane = Math.floor((sourceIndex % sideNodesPerRow) / 2)
      const sourceY =
        y +
        sourceOffset +
        Math.floor(sourceIndex / sideNodesPerRow) * lineSideRowPitch
      sourcePositions.set(id, {
        x: checkpointX + side * (sideOffset + lane * lineSidePitch),
        y: sourceY,
      })
      bottom = Math.max(bottom, sourceY + nodeHeight)
    }

    const sideSourcePitch = sources.length
      ? sourceOffset + 24 + lastSourceRow * lineSideRowPitch
      : 0
    y += Math.max(hasGates ? gatedRowPitch : simpleRowPitch, sideSourcePitch)
  }

  let origin: GraphLineOrigin = {
    line,
    position: { x: graphPadding, y: graphPadding },
  }
  const firstPosition = first && positions.get(first.id)

  if (first && firstPosition) {
    const checkpoint = { id: first.id, position: firstPosition }
    origin = hasSideOrigin
      ? sideLineOrigin(line, checkpoint, nodeWidth)
      : belowLineOrigin(line, checkpoint)
  }

  const right =
    checkpointX + nodeWidth + Math.max(rightSpace, (groupWidth - nodeWidth) / 2)

  return {
    achievementsById,
    positions: new Map(
      [...positions].reverse().concat([...sourcePositions].reverse()),
    ),
    lineOrigins: new Map([[line.id, origin]]),
    checkpointIds,
    size: {
      width:
        Math.max(right, origin.position.x + lineOriginWidth) + graphPadding,
      height:
        Math.max(bottom, origin.position.y + lineOriginHeight) + graphPadding,
    },
  }
}

export function nodeTopAnchor(position: Point): Point {
  return { x: position.x + nodeWidth / 2, y: position.y }
}

export function nodeBottomAnchor(position: Point): Point {
  return { x: position.x + nodeWidth / 2, y: position.y + nodeHeight }
}

function gateWidth(label: string) {
  return Math.max(44, label.length * 8 + 14)
}

function prerequisiteGroupsWidth(groups: readonly GraphPrerequisiteGroup[]) {
  const badges = groups.reduce(
    (width, group) => width + gateWidth(prerequisiteGroupLabel(group)),
    0,
  )

  return badges + Math.max(0, groups.length - 1) * gateGap
}

export function singlePrerequisiteId(
  groups: readonly GraphPrerequisiteGroup[],
) {
  const [group] = groups

  return groups.length === 1 &&
    group.achievementIds.length === 1 &&
    Number(group.requiredCount) === 1
    ? group.achievementIds[0]
    : undefined
}

function hasPrerequisiteGates(
  groups: readonly GraphPrerequisiteGroup[],
  achievementsById: ReadonlyMap<number, GraphAchievement>,
) {
  const singleSourceId = singlePrerequisiteId(groups)

  return (
    groups.length > 0 &&
    (singleSourceId === undefined || !achievementsById.has(singleSourceId))
  )
}

export function prerequisiteGates(
  position: Point,
  groups: readonly GraphPrerequisiteGroup[],
) {
  const anchor = nodeBottomAnchor(position)
  let left = anchor.x - prerequisiteGroupsWidth(groups) / 2

  return groups.map((group) => {
    const label = prerequisiteGroupLabel(group)
    const width = gateWidth(label)
    const gate = {
      group,
      label,
      width,
      x: left + width / 2,
      y: anchor.y + gateOffset,
    }
    left += width + gateGap

    return gate
  })
}

export function prerequisiteGroupLabel(group: GraphPrerequisiteGroup) {
  const required = Number(group.requiredCount)
  const count = group.achievementIds.length

  if (count > 0 && required === count) {
    return "All"
  }

  if (count > 1 && required === 1) {
    return "Any"
  }

  if (required > 1 && required < count) {
    return `Any ${required} of ${count}`
  }

  return `${required} of ${count}`
}
