import {
  useEffect,
  useRef,
  useState,
  type MouseEvent,
  type PointerEvent as ReactPointerEvent,
  type RefObject,
} from "react"
import type {
  GraphAchievementLine,
  Point,
} from "@/features/achievement-editor/graph/graphLayout"
import {
  scaleAt,
  type Transform,
} from "@/features/achievement-editor/graph/graphViewport"

interface TouchFrame {
  center: Point
  distance: number
}

interface TouchGesture {
  contacts: Map<number, Point>
  frame: TouchFrame
  view: Transform
  scope: GraphAchievementLine["id"] | null
  active: boolean
}

interface TouchOptions {
  viewport: RefObject<HTMLDivElement | null>
  scope: GraphAchievementLine["id"] | null
  transform: Transform
  minZoom: number
  maxZoom: number
  setView: (transform: Transform) => void
}

const dragThreshold = 6

function touchFrame(
  contacts: ReadonlyMap<number, Point>,
  viewport: HTMLDivElement,
): TouchFrame {
  const { left, top } = viewport.getBoundingClientRect()
  const points = contacts.values()
  const first = points.next().value ?? { x: left, y: top }
  const second = points.next().value
  const center = second
    ? { x: (first.x + second.x) / 2, y: (first.y + second.y) / 2 }
    : first

  return {
    center: { x: center.x - left, y: center.y - top },
    distance: second
      ? Math.max(1, Math.hypot(first.x - second.x, first.y - second.y))
      : 1,
  }
}

export function useGraphTouch({
  viewport,
  scope,
  transform,
  minZoom,
  maxZoom,
  setView,
}: TouchOptions) {
  const gesture = useRef<TouchGesture | null>(null)
  const suppressClick = useRef(false)

  const [touchPanning, setTouchPanning] = useState(false)

  useEffect(() => {
    const element = viewport.current

    if (!element) {
      return
    }

    const cancel = () => {
      if (gesture.current) {
        for (const id of gesture.current.contacts.keys()) {
          if (element.hasPointerCapture(id)) {
            element.releasePointerCapture(id)
          }
        }

        gesture.current = null
        suppressClick.current = true
        setTouchPanning(false)
      }
    }

    const release = (event: PointerEvent) => {
      const { current } = gesture

      // A badge loses its implicit capture when a drag transfers it to the canvas.
      if (
        event.type === "lostpointercapture" &&
        element.hasPointerCapture(event.pointerId)
      ) {
        return
      }

      if (!current?.contacts.delete(event.pointerId)) {
        return
      }

      if (
        event.type !== "pointerup" ||
        !(event.target instanceof Node && element.contains(event.target))
      ) {
        suppressClick.current = true
      }

      if (current.contacts.size > 0) {
        current.frame = touchFrame(current.contacts, element)
      } else {
        gesture.current = null
        setTouchPanning(false)
      }
    }

    // Replacing a checkpoint mid-touch can send the release outside the canvas.
    document.addEventListener("pointerup", release, true)
    document.addEventListener("pointercancel", release, true)
    document.addEventListener("lostpointercapture", release, true)
    window.addEventListener("blur", cancel)

    return () => {
      document.removeEventListener("pointerup", release, true)
      document.removeEventListener("pointercancel", release, true)
      document.removeEventListener("lostpointercapture", release, true)
      window.removeEventListener("blur", cancel)
      cancel()
    }
  }, [viewport, scope])

  function activateTouch(current: TouchGesture, element: HTMLDivElement) {
    current.active = true
    suppressClick.current = true
    setTouchPanning(true)

    // Leave the badge's implicit capture in place until the tap becomes a gesture.
    for (const id of current.contacts.keys()) {
      element.setPointerCapture(id)
    }
  }

  function startTouch(event: ReactPointerEvent<HTMLDivElement>) {
    if (event.pointerType !== "touch") {
      if (!gesture.current) {
        suppressClick.current = false
      }

      return false
    }

    const { currentTarget, pointerId, clientX, clientY } = event

    if (event.isPrimary) {
      gesture.current = null
    }

    const { current } = gesture
    const contacts = current?.contacts ?? new Map<number, Point>()
    contacts.set(pointerId, { x: clientX, y: clientY })
    const frame = touchFrame(contacts, currentTarget)

    if (!current) {
      suppressClick.current = false
      setTouchPanning(false)
      gesture.current = {
        contacts,
        frame,
        view: transform,
        scope,
        active: false,
      }
    } else {
      current.frame = frame
      activateTouch(current, currentTarget)
    }

    return true
  }

  function moveTouch(event: ReactPointerEvent<HTMLDivElement>) {
    const { current } = gesture

    if (!current?.contacts.has(event.pointerId) || current.scope !== scope) {
      return
    }

    const { currentTarget, pointerId, clientX, clientY } = event
    current.contacts.set(pointerId, { x: clientX, y: clientY })
    const next = touchFrame(current.contacts, currentTarget)
    const { frame, view } = current

    if (!current.active) {
      if (
        Math.hypot(
          next.center.x - frame.center.x,
          next.center.y - frame.center.y,
        ) < dragThreshold
      ) {
        return
      }

      activateTouch(current, currentTarget)
    }

    const scale = Math.max(
      minZoom,
      Math.min(maxZoom, view.scale * (next.distance / frame.distance)),
    )
    const scaled = scaleAt(view, scale, frame.center)
    current.frame = next
    current.view = {
      scale,
      x: scaled.x + next.center.x - frame.center.x,
      y: scaled.y + next.center.y - frame.center.y,
    }
    setView(current.view)
  }

  function guardTouchClick(event: MouseEvent<HTMLDivElement>) {
    if (suppressClick.current && event.detail > 0) {
      event.preventDefault()
      event.stopPropagation()
    }
  }

  return { touchPanning, startTouch, moveTouch, guardTouchClick }
}
