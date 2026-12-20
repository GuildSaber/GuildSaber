import {
  graphPadding,
  lineOriginHeight,
  lineOriginWidth,
  nodeHeight,
  nodeWidth,
  type GraphAchievementLine,
  type GraphLayout,
  type GraphLineOrigin,
  type Point,
  type Size,
} from "@/features/achievement-editor/graph/graphLayout"

export type GraphNodeId = number | `line-${GraphAchievementLine["id"]}`

export type Transform = Point & { scale: number }

export type ViewportNode = Point & Partial<Size>

export const readableZoom = 0.9

export const arrowDirections: Partial<Record<string, Point>> = {
  ArrowUp: { x: 0, y: -1 },
  ArrowDown: { x: 0, y: 1 },
  ArrowLeft: { x: -1, y: 0 },
  ArrowRight: { x: 1, y: 0 },
}

export function fitViewport(viewport: Size, graph: Size): Transform {
  const scale = Math.min(
    1,
    Math.max(1, viewport.width - 24) /
      Math.max(nodeWidth, graph.width - 2 * graphPadding),
    Math.max(1, viewport.height - 24) /
      Math.max(nodeHeight, graph.height - 2 * graphPadding),
  )

  return {
    scale,
    x: (viewport.width - graph.width * scale) / 2,
    y: (viewport.height - graph.height * scale) / 2,
  }
}

export function centerNode(
  viewport: Size,
  node: ViewportNode,
  scale: number,
): Transform {
  return {
    scale,
    x: viewport.width / 2 - (node.x + (node.width ?? nodeWidth) / 2) * scale,
    y: viewport.height / 2 - (node.y + (node.height ?? nodeHeight) / 2) * scale,
  }
}

export function revealNode(
  viewport: Size,
  node: ViewportNode,
  transform: Transform,
) {
  const left = node.x * transform.scale + transform.x
  const top = node.y * transform.scale + transform.y
  const fullyVisible =
    left >= 12 &&
    top >= 12 &&
    left + (node.width ?? nodeWidth) * transform.scale <= viewport.width - 12 &&
    top + (node.height ?? nodeHeight) * transform.scale <= viewport.height - 12

  if (fullyVisible && transform.scale >= readableZoom) {
    return transform
  }

  return centerNode(viewport, node, Math.max(transform.scale, readableZoom))
}

export function scaleAt(
  transform: Transform,
  scale: number,
  origin: Point,
): Transform {
  const ratio = scale / transform.scale

  return {
    scale,
    x: origin.x - (origin.x - transform.x) * ratio,
    y: origin.y - (origin.y - transform.y) * ratio,
  }
}

export function frameGraph(
  viewport: Size,
  graph: GraphLayout,
  { entry, focusLine }: { entry?: GraphLineOrigin; focusLine: boolean },
): Transform {
  const fitted = fitViewport(viewport, graph.size)

  if (viewport.width <= 24 || fitted.scale >= 0.68) {
    return fitted
  }

  let first: ViewportNode | undefined = graph.positions.values().next().value

  if (entry) {
    const checkpoint =
      entry.firstCheckpointId === undefined
        ? undefined
        : graph.positions.get(entry.firstCheckpointId)
    let left = Math.min(entry.position.x, checkpoint?.x ?? entry.position.x)
    let right = Math.max(
      entry.position.x + lineOriginWidth,
      (checkpoint?.x ?? left) + nodeWidth,
    )

    if (!focusLine) {
      // Show neighboring starts together when the entire row fits at a readable size.
      const row = [...graph.lineOrigins.values()].filter(
        (origin) => origin.position.y === entry.position.y,
      )
      const rowLeft = Math.min(left, ...row.map((origin) => origin.position.x))
      const rowRight = Math.max(
        right,
        ...row.map((origin) => origin.position.x + lineOriginWidth),
      )

      if ((rowRight - rowLeft) * readableZoom <= viewport.width - 24) {
        left = rowLeft
        right = rowRight
      }
    }

    first = {
      x: left,
      y: entry.position.y,
      width: right - left,
      height: lineOriginHeight,
    }
  }

  if (!first) {
    return fitted
  }

  // Keep the entry point and its next tier readable on long progression lines.
  const scale = Math.min(
    viewport.width < 520 ? 0.88 : 1,
    (viewport.width - 24) / (first.width ?? nodeWidth),
  )
  const gutter = viewport.height < 360 ? 10 : 24
  const centered = centerNode(viewport, first, scale)
  const widthLeft = viewport.width - graph.size.width * scale
  const overviewX =
    widthLeft >= 0
      ? widthLeft / 2
      : Math.max(widthLeft, Math.min(0, centered.x))

  return {
    scale,
    x: focusLine ? centered.x : overviewX,
    y:
      graph.size.height * scale <= viewport.height
        ? (viewport.height - graph.size.height * scale) / 2
        : Math.max(
            viewport.height - graph.size.height * scale,
            Math.min(
              0,
              viewport.height -
                gutter -
                (first.y + (first.height ?? nodeHeight)) * scale,
            ),
          ),
  }
}
