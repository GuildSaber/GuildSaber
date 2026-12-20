const holdDelay = 500
const moveTolerance = 10

type Position = Pick<PointerEvent, "clientX" | "clientY">
type Press = Position & Pick<PointerEvent, "pointerType" | "isPrimary">

export const createReplayPress = (onHold: () => void) => {
  let start: (Position & { timer: ReturnType<typeof setTimeout> }) | null = null
  let suppressClick = false

  const release = () => {
    clearTimeout(start?.timer)
    start = null
  }

  const cancel = () => {
    if (start) {
      suppressClick = true
      release()
    }
  }

  return {
    onPointerDown({ pointerType, isPrimary, clientX, clientY }: Press) {
      cancel()

      if (!isPrimary) {
        return
      }

      suppressClick = false

      if (pointerType === "touch") {
        const timer = setTimeout(() => {
          suppressClick = true
          onHold()
        }, holdDelay)
        start = { clientX, clientY, timer }
      }
    },
    onPointerMove({ clientX, clientY }: Position) {
      if (
        start &&
        Math.hypot(clientX - start.clientX, clientY - start.clientY) >
          moveTolerance
      ) {
        cancel()
      }
    },
    onPointerUp: release,
    onPointerCancel: cancel,
    onPointerLeave: cancel,
    onContextMenu(event: Pick<Event, "preventDefault">) {
      if (start || suppressClick) {
        event.preventDefault()
      }
    },
    onClickCapture(
      event: Pick<MouseEvent, "detail" | "preventDefault" | "stopPropagation">,
    ) {
      // Ignore the click from the touch release, but keep keyboard activation.
      if (suppressClick && event.detail > 0) {
        event.preventDefault()
        event.stopPropagation()
      }
    },
  }
}
