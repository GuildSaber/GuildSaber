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
const lineOriginPitch = lineOriginWidth + lineOriginGap
const lineOriginDrop = 34

interface AchievementColumn {
  achievement: GraphAchievement
  width: number
  leftOffset: number
  requirementWidth: number
  originLines: readonly GraphAchievementLine[]
  stackedOrigin?: GraphAchievementLine
  hasGates: boolean
}

export function layoutGraph(
  achievements: readonly GraphAchievement[],
  compact = false,
  { lines = [], showLineOrigins = true }: { lines?: readonly GraphAchievementLine[]; showLineOrigins?: boolean } = {},
): GraphLayout {
  const horizontalGap = compact ? 8 : 56
  const ordered = [...achievements].sort((left, right) => left.id - right.id)
  const achievementsById = new Map(ordered.map((achievement) => [achievement.id, achievement]))
  const linesByFirstCheckpoint = new Map<number, GraphAchievementLine[]>()
  const detachedLines: GraphAchievementLine[] = []

  for (const line of showLineOrigins ? lines : []) {
    const firstId = line.achievementIds.find((id) => achievementsById.has(id))

    if (firstId === undefined) {
      detachedLines.push(line)
    } else {
      const starts = linesByFirstCheckpoint.get(firstId) ?? []
      starts.push(line)
      linesByFirstCheckpoint.set(firstId, starts)
    }
  }

  const { ranks, tracks: trackIds } = arrangeAchievementGraph(ordered, lines)
  const standalone = ordered.filter(({ id }) => !ranks.has(id))
  const lowestRank = Math.min(...ranks.values())

  function columnFor(achievement: GraphAchievement, rank?: number): AchievementColumn {
    const originLines = linesByFirstCheckpoint.get(achievement.id) ?? []
    const [firstOrigin] = originLines
    // The lowest prerequisite-free checkpoints have free space beneath the dependency rows.
    const stackedOrigin =
      rank === lowestRank && originLines.length === 1 && achievement.prerequisiteGroups.length === 0
        ? firstOrigin
        : undefined
    const sideCount = stackedOrigin ? 0 : originLines.length
    const stackedWidth = stackedOrigin ? lineOriginWidth + 8 - horizontalGap : 0
    const requirementWidth = Math.max(nodeWidth, stackedWidth, prerequisiteGroupsWidth(achievement.prerequisiteGroups))

    return {
      achievement,
      width: requirementWidth + sideCount * lineOriginPitch,
      leftOffset: (requirementWidth - nodeWidth) / 2 + Math.floor(sideCount / 2) * lineOriginPitch,
      requirementWidth,
      originLines,
      stackedOrigin,
      hasGates: hasPrerequisiteGates(achievement.prerequisiteGroups, achievementsById),
    }
  }

  const gatedRanks = new Set<number>()
  const columns = new Map<number, AchievementColumn>()

  for (const achievement of ordered) {
    const rank = ranks.get(achievement.id)

    if (rank === undefined) {
      continue
    }

    const column = columnFor(achievement, rank)
    columns.set(achievement.id, column)

    if (column.hasGates) {
      gatedRanks.add(rank)
    }
  }

  const gridColumns = Math.min(5, standalone.length, Math.ceil(Math.sqrt(standalone.length * 1.65)))
  const gridRows = Array.from({ length: Math.ceil(standalone.length / Math.max(gridColumns, 1)) }, (_, row) =>
    standalone.slice(row * gridColumns, (row + 1) * gridColumns).map((achievement) => columnFor(achievement)),
  )
  const detachedColumns = Math.min(compact ? 2 : 4, Math.ceil(Math.sqrt(detachedLines.length)))
  const detachedWidth = detachedColumns ? detachedColumns * (lineOriginWidth + horizontalGap) - horizontalGap : 0
  const rowWidth = (row: readonly AchievementColumn[]) =>
    row.reduce((total, column) => total + column.width + horizontalGap, -horizontalGap)
  const tracks = trackIds.map((ids) => {
    const items = ids.flatMap((id) => columns.get(id) ?? [])
    const left = Math.max(...items.map((column) => column.leftOffset))
    const right = Math.max(...items.map((column) => column.width - column.leftOffset))

    return { items, left, width: left + right }
  })
  const trackWidth = tracks.reduce((sum, track) => sum + track.width + horizontalGap, -horizontalGap)
  const contentWidth = Math.max(0, detachedWidth, ...gridRows.map(rowWidth), trackWidth)
  const positions = new Map<number, Point>()
  const lineOrigins = new Map<GraphAchievementLine["id"], GraphLineOrigin>()
  const rowPositions = new Map<number, number>()
  const rowRanks = [...new Set(ranks.values())].sort((left, right) => left - right)
  let rowY = graphPadding

  function placeColumn(column: AchievementColumn, x: number, y: number) {
    const { achievement, leftOffset, requirementWidth, originLines, stackedOrigin } = column
    const position = { x: x + leftOffset, y }
    const checkpoint = { id: achievement.id, position }
    positions.set(achievement.id, position)

    if (stackedOrigin) {
      lineOrigins.set(stackedOrigin.id, belowLineOrigin(stackedOrigin, checkpoint))

      return
    }

    for (const [index, line] of originLines.entries()) {
      lineOrigins.set(line.id, sideLineOrigin(line, checkpoint, { width: requirementWidth, index }))
    }
  }

  for (const rank of [...rowRanks].reverse()) {
    rowPositions.set(rank, rowY)
    rowY += gatedRanks.has(rank) ? gatedRowPitch : simpleRowPitch
  }

  let trackX = graphPadding + (contentWidth - trackWidth) / 2
  for (const track of tracks) {
    for (const column of track.items) {
      const rank = ranks.get(column.achievement.id) ?? 0
      placeColumn(column, trackX + track.left - column.leftOffset, rowPositions.get(rank) ?? graphPadding)
    }

    trackX += track.width + horizontalGap
  }

  const bottomGates = gatedRanks.has(rowRanks[0])
  const lowestRowY = rowPositions.get(rowRanks[0])
  const lowestNodeBottom =
    lowestRowY === undefined ? graphPadding : lowestRowY + nodeHeight + (bottomGates ? gateOffset + gateHeight / 2 : 0)
  const connectedBottom = Math.max(
    lowestNodeBottom,
    ...Array.from(lineOrigins.values(), ({ position }) => position.y + lineOriginHeight),
  )
  const gridTop = connectedBottom + (ranks.size ? 72 : 0)

  for (const [index, row] of gridRows.entries()) {
    let x = graphPadding + (contentWidth - rowWidth(row)) / 2

    for (const column of row) {
      placeColumn(column, x, gridTop + index * gridRowPitch)
      x += column.width + horizontalGap
    }
  }

  let bottom = gridRows.length ? gridTop + (gridRows.length - 1) * gridRowPitch + nodeHeight : connectedBottom
  const detachedTop = bottom + (ordered.length ? 56 : 0)

  for (const [index, line] of detachedLines.entries()) {
    const row = Math.floor(index / detachedColumns)
    const rowColumns = Math.min(detachedColumns, detachedLines.length - row * detachedColumns)
    const width = rowColumns * (lineOriginWidth + horizontalGap) - horizontalGap
    const position = {
      x: graphPadding + (contentWidth - width) / 2 + (index % detachedColumns) * (lineOriginWidth + horizontalGap),
      y: detachedTop + row * (lineOriginHeight + 32),
    }
    lineOrigins.set(line.id, { line, position })
    bottom = position.y + lineOriginHeight
  }

  return {
    achievementsById,
    positions,
    lineOrigins,
    size: {
      width: graphPadding * 2 + contentWidth,
      height: bottom + graphPadding,
    },
  }
}

function sideLineOrigin(
  line: GraphAchievementLine,
  { id: firstCheckpointId, position: checkpoint }: { id: number; position: Point },
  { width, index }: { width: number; index: number },
): GraphLineOrigin {
  const side = index % 2 ? -1 : 1
  const lane = Math.floor(index / 2)
  const center = checkpoint.x + nodeWidth / 2
  const offset = width / 2 + lineOriginGap + lane * lineOriginPitch
  const position = {
    x: center + side * offset - (side < 0 ? lineOriginWidth : 0),
    y: checkpoint.y + lineOriginDrop,
  }
  const startX = side > 0 ? position.x : position.x + lineOriginWidth
  const startY = position.y + lineOriginHeight / 2
  const elbowX = startX - side * (lineOriginGap / 2)
  // Side entry stays above prerequisite paths and below the checkpoint and visibility badges.
  const endX = center + side * (achievementEmblemSize / 2 + 3)
  const endY = checkpoint.y + 36 - Math.min(lane, 2) * 6

  return {
    line,
    position,
    firstCheckpointId,
    path: `M ${startX} ${startY} H ${elbowX} V ${endY} H ${endX}`,
  }
}

function belowLineOrigin(line: GraphAchievementLine, { id, position: checkpoint }: { id: number; position: Point }) {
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
) {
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
    ...checkpoints.map(({ prerequisiteGroups }) => prerequisiteGroupsWidth(prerequisiteGroups)),
  )
  const sideOffset = Math.max(220, groupWidth / 2 + nodeWidth / 2 + 68)
  const mostSources = Math.max(0, ...steps.map(({ sources }) => sources.length))
  const leftSpace = mostSources === 0 ? 0 : sideOffset + (mostSources > 2 ? lineSidePitch : 0)
  const rightSpace = mostSources < 2 ? 0 : sideOffset + (mostSources > 3 ? lineSidePitch : 0)
  const first = checkpoints.at(0)
  const hasSideOrigin = Boolean(first?.prerequisiteGroups.length)
  const originInset = hasSideOrigin ? 0 : (lineOriginWidth - nodeWidth) / 2
  const checkpointX = graphPadding + Math.max(leftSpace, (groupWidth - nodeWidth) / 2, originInset)
  const positions = new Map<number, Point>()
  const sourcePositions = new Map<number, Point>()
  let y = graphPadding
  let bottom = graphPadding

  for (let index = steps.length - 1; index >= 0; index -= 1) {
    const { achievement, sources } = steps[index]
    positions.set(achievement.id, { x: checkpointX, y })
    const lastSourceRow = Math.max(0, Math.ceil(sources.length / sideNodesPerRow) - 1)
    const hasGates = hasPrerequisiteGates(achievement.prerequisiteGroups, achievementsById)
    const gateRoom = hasGates ? gateOffset + gateHeight / 2 : 0
    const sourceOffset = hasGates ? lineGatedPrerequisiteOffset : linePrerequisiteOffset
    bottom = Math.max(bottom, y + nodeHeight + gateRoom)

    for (const [sourceIndex, id] of sources.entries()) {
      const side = sourceIndex % 2 ? 1 : -1
      const lane = Math.floor((sourceIndex % sideNodesPerRow) / 2)
      const sourceY = y + sourceOffset + Math.floor(sourceIndex / sideNodesPerRow) * lineSideRowPitch
      sourcePositions.set(id, { x: checkpointX + side * (sideOffset + lane * lineSidePitch), y: sourceY })
      bottom = Math.max(bottom, sourceY + nodeHeight)
    }

    const sideSourcePitch = sources.length ? sourceOffset + 24 + lastSourceRow * lineSideRowPitch : 0
    y += Math.max(hasGates ? gatedRowPitch : simpleRowPitch, sideSourcePitch)
  }

  let origin: GraphLineOrigin = { line, position: { x: graphPadding, y: graphPadding } }
  const firstPosition = first && positions.get(first.id)

  if (first && firstPosition) {
    const checkpoint = { id: first.id, position: firstPosition }
    origin = hasSideOrigin
      ? sideLineOrigin(line, checkpoint, { width: nodeWidth, index: 0 })
      : belowLineOrigin(line, checkpoint)
  }

  const right = checkpointX + nodeWidth + Math.max(rightSpace, (groupWidth - nodeWidth) / 2)

  return {
    achievementsById,
    positions: new Map([...positions].reverse().concat([...sourcePositions].reverse())),
    lineOrigins: new Map([[line.id, origin]]),
    checkpointIds,
    size: {
      width: Math.max(right, origin.position.x + lineOriginWidth) + graphPadding,
      height: Math.max(bottom, origin.position.y + lineOriginHeight) + graphPadding,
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
  const badges = groups.reduce((width, group) => width + gateWidth(prerequisiteGroupLabel(group)), 0)

  return badges + Math.max(0, groups.length - 1) * gateGap
}

export function singlePrerequisiteId(groups: readonly GraphPrerequisiteGroup[]) {
  const [group] = groups

  return groups.length === 1 && group.achievementIds.length === 1 && Number(group.requiredCount) === 1
    ? group.achievementIds[0]
    : undefined
}

function hasPrerequisiteGates(
  groups: readonly GraphPrerequisiteGroup[],
  achievementsById: ReadonlyMap<number, GraphAchievement>,
) {
  const singleSourceId = singlePrerequisiteId(groups)

  return groups.length > 0 && (singleSourceId === undefined || !achievementsById.has(singleSourceId))
}

export function prerequisiteGates(position: Point, groups: readonly GraphPrerequisiteGroup[]) {
  const anchor = nodeBottomAnchor(position)
  let left = anchor.x - prerequisiteGroupsWidth(groups) / 2

  return groups.map((group) => {
    const label = prerequisiteGroupLabel(group)
    const width = gateWidth(label)
    const gate = { group, label, width, x: left + width / 2, y: anchor.y + gateOffset }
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
