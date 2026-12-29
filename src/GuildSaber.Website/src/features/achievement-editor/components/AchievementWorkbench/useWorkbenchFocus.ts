import { useCallback, useLayoutEffect, useRef, useState } from "react"
import { isDefined } from "remeda"
import type {
  LineId,
  SelectionChange,
} from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbenchModel"
import type { GraphCanvasHandle } from "@/features/achievement-editor/components/GraphCanvas"
import type { LineInspectorHandle } from "@/features/achievement-editor/components/LineInspector"
import type { AchievementView } from "@/features/achievement-editor/graph/achievementViews"
import { useCloseSidebarPortal } from "@/components/SideBar"

interface FocusTarget {
  origin?: LineId
  achievementId?: number
}

interface FocusOptions extends FocusTarget {
  busy: boolean
  isDesktop: boolean
  showGraph: boolean
  workspaceVisible: boolean
  view: AchievementView
}

function selectionTarget(
  workspace: HTMLElement | null,
  { origin, achievementId }: FocusTarget,
) {
  const line = isDefined(origin)
    ? workspace?.querySelector<HTMLElement>(`[data-line-id="${origin}"]`)
    : null

  if (!isDefined(achievementId)) {
    return line
  }

  // The same checkpoint can appear in several lines.
  const selector = `[data-achievement-id="${achievementId}"]`

  return (
    line?.closest("section")?.querySelector<HTMLElement>(selector) ??
    workspace?.querySelector<HTMLElement>(selector)
  )
}

export function useWorkbenchFocus({
  busy,
  isDesktop,
  showGraph,
  workspaceVisible,
  view,
  origin,
  achievementId,
}: FocusOptions) {
  const [target, focusWorkspace] = useState<FocusTarget | null>(null)

  const inspector = useRef<HTMLDivElement>(null)
  const checkpointSection = useRef<HTMLElement>(null)
  const viewport = useRef<HTMLDivElement>(null)
  const graphCanvas = useRef<GraphCanvasHandle>(null)
  const lineInspector = useRef<LineInspectorHandle>(null)
  const closeSidebarPortal = useCloseSidebarPortal()

  const revealSelection = useCallback(() => {
    if (showGraph) {
      graphCanvas.current?.centerSelection()

      return
    }

    const selected = selectionTarget(viewport.current, {
      origin,
      achievementId,
    })
    const row = isDefined(achievementId)
      ? selected
      : selected?.closest("section")
    row?.scrollIntoView({
      block: "nearest",
      inline: "nearest",
      behavior: "instant",
    })
  }, [achievementId, origin, showGraph])

  useLayoutEffect(() => {
    if (!showGraph && workspaceVisible) {
      revealSelection()
    }
  }, [revealSelection, showGraph, workspaceVisible, view])

  // A save may finish before the workspace controls are enabled again.
  useLayoutEffect(() => {
    if (busy || !target) {
      return
    }

    const frame = requestAnimationFrame(() => {
      if (!isDesktop) {
        viewport.current?.scrollIntoView({ block: "start" })
      }

      const element =
        selectionTarget(viewport.current, target) ?? viewport.current
      element?.focus({ preventScroll: true })
      focusWorkspace(null)
    })

    return () => cancelAnimationFrame(frame)
  }, [busy, target, isDesktop])

  const focusInspector = useCallback(
    (checkpoints = false, addedId?: number) => {
      const focus = () => {
        if (!isDesktop && !checkpoints) {
          window.scrollTo({ top: 0, behavior: "instant" })
        }

        const panel = checkpoints
          ? checkpointSection.current
          : inspector.current
        const name = isDesktop
          ? panel?.querySelector<HTMLInputElement>("input[data-new-name]")
          : null
        const destination = name ?? panel
        destination?.focus({ preventScroll: true })

        if (checkpoints) {
          const checkpoint = isDefined(addedId)
            ? panel?.querySelector<HTMLElement>(
                `[data-checkpoint-id="${addedId}"]`,
              )
            : null
          checkpoint?.focus({ preventScroll: true })
          const row = checkpoint ?? panel
          row?.scrollIntoView({ block: "nearest" })
        }
      }

      if (!closeSidebarPortal(focus)) {
        requestAnimationFrame(focus)
      }
    },
    [closeSidebarPortal, isDesktop],
  )

  const focusSelection = (
    change: SelectionChange,
    same: boolean,
    lineId: LineId | null,
  ) => {
    const { selection: next, focusCheckpoints, appendCheckpoint } = change

    if (same && change.recenter) {
      requestAnimationFrame(revealSelection)
    }

    if (next && !next.browseOnly) {
      const source = document.activeElement
      const keepFocus =
        isDesktop &&
        !same &&
        next.kind === "achievement" &&
        isDefined(next.id) &&
        !inspector.current?.contains(source) &&
        !source?.closest('[role="alertdialog"]')

      if (!keepFocus) {
        focusInspector(focusCheckpoints, appendCheckpoint)
      }

      return
    }

    if (same || change.stayOnControls) {
      return
    }

    if (next?.kind === "achievement") {
      focusWorkspace({
        origin: next.originLineId ?? change.lineId ?? lineId ?? undefined,
        achievementId: next.id,
      })
    } else {
      focusWorkspace({ origin: next?.id })
    }
  }

  return {
    focusSelection,
    inspector,
    checkpointSection,
    viewport,
    graphCanvas,
    lineInspector,
    target,
    focusWorkspace,
    focusInspector,
  }
}
