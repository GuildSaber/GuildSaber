import { useLayoutEffect, useRef, useState, type KeyboardEvent } from "react"
import { isDefined } from "remeda"

// Leave room for the emblem, connector, and a short two-line label.
const checkpointWidth = 116

export function useCheckpointNavigation(
  total: number,
  selected: number,
  addedId?: number,
) {
  const track = useRef<HTMLOListElement>(null)

  const [range, setRange] = useState({ first: 0, last: 0 })

  function measure() {
    const row = track.current
    const width = row?.firstElementChild?.getBoundingClientRect().width

    if (!row || !width) {
      return
    }

    const first = Math.max(0, Math.round(row.scrollLeft / width))
    const last = Math.min(
      row.childElementCount,
      Math.round((row.scrollLeft + row.clientWidth) / width),
    )
    setRange((old) =>
      old.first === first && old.last === last ? old : { first, last },
    )
  }

  useLayoutEffect(() => {
    const row = track.current

    if (!row) {
      return
    }

    const resize = () => {
      if (!row.clientWidth) {
        return
      }

      const columns = Math.max(1, Math.round(row.clientWidth / checkpointWidth))
      row.style.setProperty("--columns", String(columns))
      // Resizing the inspector must not scroll the workspace to another line sharing this checkpoint.
      const current = row.querySelector("[aria-pressed=true]")?.parentElement

      if (current) {
        const left = current.offsetLeft
        const right = left + current.offsetWidth
        row.scrollTo({
          left: Math.min(
            left,
            Math.max(right - row.clientWidth, row.scrollLeft),
          ),
          behavior: "instant",
        })
      }

      measure()
    }
    // A different column count can wrap titles and change this row's height.
    let frame = 0
    const observer = new ResizeObserver(() => {
      cancelAnimationFrame(frame)
      frame = requestAnimationFrame(resize)
    })
    observer.observe(row)
    resize()

    return () => {
      observer.disconnect()
      cancelAnimationFrame(frame)
    }
  }, [total])

  useLayoutEffect(() => {
    if (isDefined(addedId)) {
      track.current
        ?.querySelector(`[data-achievement-id="${addedId}"]`)
        ?.scrollIntoView({
          block: "nearest",
          inline: "nearest",
          behavior: "instant",
        })
    }
  }, [addedId])

  const pageSize = Math.max(1, range.last - range.first)

  function show(index: number, focus = false) {
    const item = track.current?.children.item(index)
    const distant =
      index < range.first - pageSize || index >= range.last + pageSize
    item?.scrollIntoView({
      block: "nearest",
      inline: focus ? "nearest" : "start",
      behavior: distant ? "instant" : "auto",
    })

    if (focus) {
      item?.querySelector("button")?.focus({ preventScroll: true })
    }
  }

  function navigate(event: KeyboardEvent, index: number) {
    const steps: Record<string, number> = {
      ArrowRight: index + 1,
      ArrowLeft: index - 1,
      Home: 0,
      End: total - 1,
    }

    if (
      !Object.hasOwn(steps, event.key) ||
      event.altKey ||
      event.ctrlKey ||
      event.metaKey
    ) {
      return
    }

    event.preventDefault()
    show(Math.min(total - 1, Math.max(0, steps[event.key])), true)
  }

  const tabStop =
    selected >= range.first && selected < range.last ? selected : range.first

  return { track, range, pageSize, measure, show, navigate, tabStop }
}
