import {
  nodeHeight,
  nodeWidth,
  simpleRowPitch,
  type Point,
  type Size,
} from "@/features/achievement-editor/graph/graphLayout"

export type RoutingObstacle = Point & Size

export function prerequisitePath(
  start: Point,
  end: Point,
  route?: {
    targetX: number
    fromLineSide: boolean
    bendFraction?: number
    obstacles: readonly RoutingObstacle[]
  },
) {
  if (end.y >= start.y) {
    const targetX = route?.targetX ?? end.x
    const side = start.x < targetX ? -1 : 1

    return pathViaLane(start, end, {
      x: targetX + side * (nodeWidth / 2 + 4),
      obstacles: route?.obstacles,
    })
  }

  const distance = start.y - end.y

  if (
    route &&
    ((route.fromLineSide && distance > nodeHeight) || distance > simpleRowPitch)
  ) {
    if (hasClearVerticalPath(start, end, route.obstacles)) {
      return elbowPath(start, end, 0.5)
    }

    const side = Math.sign(start.x - route.targetX) || -1

    return pathViaLane(start, end, {
      x: route.targetX + side * (nodeWidth / 2 + (route.fromLineSide ? 52 : 4)),
      obstacles: route.obstacles,
    })
  }

  return elbowPath(start, end, route?.bendFraction ?? 0.5)
}

function hasClearVerticalPath(
  start: Point,
  end: Point,
  obstacles: readonly RoutingObstacle[],
) {
  return (
    start.x === end.x &&
    start.y > end.y &&
    obstacles.every(
      (rect) =>
        start.x <= rect.x ||
        start.x >= rect.x + rect.width ||
        rect.y >= start.y ||
        rect.y + rect.height <= end.y,
    )
  )
}

function elbowPath(start: Point, end: Point, bendFraction: number) {
  if (start.x === end.x) {
    return `M ${start.x} ${start.y} V ${end.y}`
  }

  return `M ${start.x} ${start.y} V ${end.y + (start.y - end.y) * bendFraction} H ${end.x} V ${end.y}`
}

function pathViaLane(
  start: Point,
  end: Point,
  { x, obstacles }: { x: number; obstacles?: readonly RoutingObstacle[] },
) {
  const clearance = 12
  const exitY = start.y - clearance
  const entryY = end.y + clearance
  let laneX = x

  if (obstacles?.length) {
    // Only skipped rows and return paths need a free corridor. Consider the occupied band, including its two elbows.
    const band = obstacles.filter(
      (rect) =>
        rect.y < Math.max(exitY, entryY) &&
        rect.y + rect.height > Math.min(exitY, entryY),
    )
    const clear = (lane: number) =>
      band.every((rect) => {
        const right = rect.x + rect.width
        const bottom = rect.y + rect.height
        const blocksElbow = (portX: number, y: number) =>
          y > rect.y &&
          y < bottom &&
          Math.min(lane, portX) < right &&
          Math.max(lane, portX) > rect.x

        return (
          (lane <= rect.x || lane >= right) &&
          !blocksElbow(start.x, exitY) &&
          !blocksElbow(end.x, entryY)
        )
      })

    if (!clear(x)) {
      const lanes = new Set(
        band.flatMap((rect) => [rect.x - 4, rect.x + rect.width + 4]),
      )
      const length = (lane: number) =>
        Math.abs(lane - start.x) + Math.abs(lane - end.x)
      const byDistance = (a: number, b: number) =>
        length(a) - length(b) || Math.abs(a - x) - Math.abs(b - x)
      laneX = [...lanes].sort(byDistance).find(clear) ?? x
    }
  }

  return `M ${start.x} ${start.y} V ${exitY} H ${laneX} V ${entryY} H ${end.x} V ${end.y}`
}
