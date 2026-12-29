import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type KeyboardEvent,
  type PointerEvent,
  type RefObject,
} from "react"
import { isDefined } from "remeda"
import {
  nodeHeight,
  nodeWidth,
  type GraphAchievementLine,
  type GraphLayout,
  type GraphLineOrigin,
  type Point,
  type Size,
} from "@/features/achievement-editor/graph/graphLayout"
import {
  arrowDirections,
  centerNode,
  fitViewport,
  frameGraph,
  readableZoom,
  scaleAt,
  type Transform,
  type GraphNodeId,
  type ViewportNode,
} from "@/features/achievement-editor/graph/graphViewport"
import { useGraphTouch } from "@/features/achievement-editor/hooks/useGraphTouch"

interface ScopedView {
  scope: GraphAchievementLine["id"] | null
  transform: Transform | null
  selectionAtFit?: GraphNodeId
  viewportAtFit?: Size
}

interface Pan {
  pointerId: number
  origin: Point
  view: Transform
}

interface GraphViewportOptions {
  viewport: RefObject<HTMLDivElement | null>
  viewportSize: Size
  scope: ScopedView["scope"]
  graph: GraphLayout
  entry?: GraphLineOrigin
  selectedId?: GraphNodeId
  selectedPosition?: ViewportNode
}

const maxZoom = 1.8
const zoomFactor = 1.2

function revealNode(viewport: Size, node: ViewportNode, transform: Transform) {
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

export function useGraphViewport({
  viewport,
  viewportSize,
  scope,
  graph,
  entry,
  selectedId,
  selectedPosition,
}: GraphViewportOptions) {
  const pan = useRef<Pan | null>(null)

  const [panning, setPanning] = useState(false)
  const [view, setScopedView] = useState<ScopedView | null>(null)

  const { width, height } = graph.size

  const fitted = useMemo(
    () => fitViewport(viewportSize, { width, height }),
    [viewportSize, width, height],
  )
  const {
    x: initialX,
    y: initialY,
    scale: initialScale,
  } = useMemo(
    () => frameGraph(viewportSize, graph, { entry, focusLine: scope !== null }),
    [viewportSize, graph, entry, scope],
  )
  const resolveTransform = useCallback(
    (current: ScopedView | null) =>
      current?.scope === scope
        ? (current.transform ?? fitted)
        : { x: initialX, y: initialY, scale: initialScale },
    [scope, fitted, initialX, initialY, initialScale],
  )

  const transform = resolveTransform(view)
  const minZoom = Math.min(0.25, fitted.scale)

  const setView = (next: Transform) => setScopedView({ scope, transform: next })

  const { touchPanning, startTouch, moveTouch, guardTouchClick } =
    useGraphTouch({
      viewport,
      scope,
      transform,
      minZoom,
      maxZoom,
      setView,
    })

  const {
    x: selectedX,
    y: selectedY,
    width: selectedWidth,
    height: selectedHeight,
  } = selectedPosition ?? {}

  useEffect(() => {
    if (
      !isDefined(selectedX) ||
      !isDefined(selectedY) ||
      viewportSize.width <= 1
    ) {
      return
    }

    const frame = requestAnimationFrame(() => {
      setScopedView((current) => {
        if (
          current?.scope === scope &&
          current.transform === null &&
          current.selectionAtFit === selectedId &&
          current.viewportAtFit?.width === viewportSize.width &&
          current.viewportAtFit.height === viewportSize.height
        ) {
          return current
        }

        if (scope !== null && typeof selectedId === "string") {
          return {
            scope,
            transform: { x: initialX, y: initialY, scale: initialScale },
          }
        }

        const currentView = resolveTransform(current)
        const position = {
          x: selectedX,
          y: selectedY,
          width: selectedWidth,
          height: selectedHeight,
        }

        return {
          scope,
          transform: centerNode(
            viewportSize,
            position,
            Math.max(currentView.scale, readableZoom),
          ),
        }
      })
    })

    return () => cancelAnimationFrame(frame)
  }, [
    selectedId,
    selectedX,
    selectedY,
    selectedWidth,
    selectedHeight,
    viewportSize,
    scope,
    resolveTransform,
    initialX,
    initialY,
    initialScale,
  ])

  useEffect(() => {
    const element = viewport.current

    if (!element) {
      return
    }

    const onWheel = (event: WheelEvent) => {
      event.preventDefault()
      const bounds = element.getBoundingClientRect()
      const origin = {
        x: event.clientX - bounds.left,
        y: event.clientY - bounds.top,
      }
      const unit = [1, 16, viewportSize.height][event.deltaMode] ?? 1
      const normalizedDelta = event.deltaY * unit

      setScopedView((current) => {
        const initial = resolveTransform(current)

        if (!event.ctrlKey && !event.metaKey) {
          return {
            scope,
            transform: {
              ...initial,
              x: initial.x - event.deltaX * unit,
              y: initial.y - normalizedDelta,
            },
          }
        }

        const factor = Math.exp(-normalizedDelta * 0.004)
        const scale = Math.max(
          minZoom,
          Math.min(maxZoom, initial.scale * factor),
        )

        return { scope, transform: scaleAt(initial, scale, origin) }
      })
    }

    element.addEventListener("wheel", onWheel, { passive: false })

    return () => element.removeEventListener("wheel", onWheel)
  }, [viewport, scope, resolveTransform, minZoom, viewportSize.height])

  const fit = () =>
    setScopedView({
      scope,
      transform: null,
      selectionAtFit: selectedId,
      viewportAtFit: viewportSize,
    })

  const centerSelection = selectedPosition
    ? () =>
        setView(
          centerNode(
            viewportSize,
            selectedPosition,
            Math.max(transform.scale, 1),
          ),
        )
    : undefined

  const reveal = useCallback(
    (position: ViewportNode) => {
      setScopedView((current) => ({
        scope,
        transform: revealNode(
          viewportSize,
          position,
          resolveTransform(current),
        ),
      }))
    },
    [scope, resolveTransform, viewportSize],
  )

  function zoomTo(target: number) {
    const scale = Math.max(minZoom, Math.min(maxZoom, target))
    setView(
      scaleAt(transform, scale, {
        x: viewportSize.width / 2,
        y: viewportSize.height / 2,
      }),
    )
  }

  function startPan(event: PointerEvent<HTMLDivElement>) {
    if (startTouch(event)) {
      return
    }

    if (
      event.button !== 0 ||
      event.target !== event.currentTarget ||
      !event.isPrimary
    ) {
      return
    }

    event.currentTarget.setPointerCapture(event.pointerId)
    pan.current = {
      pointerId: event.pointerId,
      origin: { x: event.clientX, y: event.clientY },
      view: transform,
    }
    setPanning(true)
  }

  function movePan(event: PointerEvent<HTMLDivElement>) {
    if (event.pointerType === "touch") {
      moveTouch(event)

      return
    }

    const start = pan.current

    if (!start || start.pointerId !== event.pointerId) {
      return
    }

    setView({
      x: start.view.x + event.clientX - start.origin.x,
      y: start.view.y + event.clientY - start.origin.y,
      scale: start.view.scale,
    })
  }

  function stopPan(event: PointerEvent<HTMLDivElement>) {
    if (pan.current?.pointerId === event.pointerId) {
      pan.current = null
      setPanning(false)
    }
  }

  function onViewportKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (
      event.currentTarget !== event.target ||
      event.ctrlKey ||
      event.metaKey ||
      event.altKey
    ) {
      return
    }

    const direction = arrowDirections[event.key]

    if (direction) {
      event.preventDefault()
      setView({
        x: transform.x - direction.x * 60,
        y: transform.y - direction.y * 60,
        scale: transform.scale,
      })
    } else if (event.key === "+" || event.key === "=") {
      event.preventDefault()
      zoomTo(transform.scale * zoomFactor)
    } else if (event.key === "-") {
      event.preventDefault()
      zoomTo(transform.scale / zoomFactor)
    } else if (event.key === "0") {
      event.preventDefault()
      fit()
    }
  }

  return {
    transform,
    minZoom,
    maxZoom,
    zoomIn: () => zoomTo(transform.scale * zoomFactor),
    zoomOut: () => zoomTo(transform.scale / zoomFactor),
    resetZoom: () => zoomTo(1),
    fit,
    centerSelection,
    reveal,
    viewportBindings: {
      "data-panning": panning || touchPanning,
      onKeyDown: onViewportKeyDown,
      onPointerDown: startPan,
      onPointerMove: movePan,
      onPointerUp: stopPan,
      onPointerCancel: stopPan,
      onLostPointerCapture: stopPan,
      onClickCapture: guardTouchClick,
    },
  }
}
