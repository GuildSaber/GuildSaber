import { useState } from "react"
import { isDefined } from "remeda"
import { useEventListener, useMediaQuery } from "usehooks-ts"
import type { GraphPick } from "@/features/achievement-editor/components/InspectorControls"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import type {
  AchievementSection,
  EditorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import type { AchievementGraphConfiguration } from "@/features/achievement-editor/queries/graph"
import { useWorkbenchFocus } from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbenchFocus"
import {
  useWorkbenchModel,
  type CatalogKind,
  type SelectionChange,
  type LineId,
  type Selection,
} from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbenchModel"

interface PickFilter {
  search: string
  lineId?: LineId
}

interface Options {
  graph: AchievementGraphConfiguration
  draft: EditorDraft | null
  busy: boolean
  onDraftChange: (draft: EditorDraft | null) => void
}

function lineDraft(
  graph: AchievementGraphConfiguration,
  { selection, appendCheckpoint }: SelectionChange,
): EditorDraft | null {
  if (!isDefined(appendCheckpoint)) {
    return null
  }

  const line = graph.lines.find(({ id }) => id === selection?.id)
  const baseline = {
    name: line?.name ?? "",
    achievementIds: line?.achievementIds ?? [],
  }
  const value = {
    ...baseline,
    achievementIds: [...baseline.achievementIds, appendCheckpoint],
  }

  return { kind: "line", id: selection?.id, state: { baseline, value } }
}

export type Workbench = ReturnType<typeof useWorkbench>

export function useWorkbench({ graph, draft, busy, onDraftChange }: Options) {
  const [openingDraft, setOpeningDraft] = useState(draft)
  const [selection, setSelection] = useState<Selection | null>(
    () =>
      draft && {
        kind: draft.kind,
        id: draft.kind === "profile" ? undefined : draft.id,
      },
  )
  const [pending, setPending] = useState<SelectionChange | null>(null)
  const [section, setSection] = useState<AchievementSection>(
    draft?.kind === "achievement" ? draft.section : "details",
  )
  const [catalog, setCatalog] = useState<{ kind: CatalogKind; search: string }>(
    {
      kind: draft?.kind === "line" ? "line" : "achievement",
      search: "",
    },
  )
  const [requestedPick, setPick] = useState<(GraphPick & PickFilter) | null>(
    null,
  )

  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const model = useWorkbenchModel(graph, selection, draft)

  const {
    activeAchievement,
    activeLine,
    editingLineId,
    view,
    lineId,
    setView,
    changeView,
    showLinePreview,
    setPreviewingLine,
    views,
    missing,
    focusedLine,
  } = model
  const pick = missing ? null : requestedPick
  const creating = !isDefined(selection?.id) ? selection?.kind : undefined

  const dirty = draft !== null

  const showInspector = Boolean(selection && !selection.browseOnly)

  const inspecting = showInspector && !pick && !showLinePreview

  const showGraph = view === "prerequisites" || Boolean(pick)

  const focus = useWorkbenchFocus({
    busy,
    isDesktop,
    showGraph,
    view,
    workspaceVisible: isDesktop || !inspecting,
    origin: selection?.originLineId ?? lineId ?? editingLineId,
    achievementId: activeAchievement?.id,
  })

  // Saving the last prerequisite can move a checkpoint out of the graph.
  if (
    isDefined(focus.target?.achievementId) &&
    view === "prerequisites" &&
    !focusedLine
  ) {
    const destination = views.viewFor(focus.target.achievementId, view)

    if (destination !== view) {
      setView(destination)
    }
  }

  const finishPicking = () => {
    setPick(null)
    focus.focusInspector(pick?.kind === "checkpoint")
  }

  useEventListener("keydown", (event) => {
    if (
      pick &&
      event.key === "Escape" &&
      !event.defaultPrevented &&
      !(
        event.target instanceof Element &&
        event.target.closest('[role="dialog"], [role="alertdialog"]')
      )
    ) {
      finishPicking()
    }
  })

  const changeCatalog = (kind: CatalogKind) => setCatalog({ kind, search: "" })

  const applySelection = (change: SelectionChange, same = false) => {
    setSelection(change.selection)
    setSection(change.section ?? "details")
    setPick(null)

    if (!same) {
      setPending(null)
      setOpeningDraft(lineDraft(graph, change))
      onDraftChange(null)
    }

    if (change.catalog) {
      changeCatalog(change.catalog)
    }

    model.selectView(change, same)
    focus.focusSelection(change, same, lineId)
  }

  const select = (change: SelectionChange) => {
    if (busy) {
      return
    }

    const next = change.selection
    const same = Boolean(
      next &&
      next.kind === selection?.kind &&
      next.id === selection.id &&
      Boolean(next.browseOnly) === Boolean(selection.browseOnly),
    )

    if (!same && dirty && !missing) {
      setPending(change)

      return
    }

    applySelection(change, same)
  }

  const start = (kind: CatalogKind) =>
    select({
      selection: { kind },
      catalog: kind,
      lineId: kind === "line" ? "draft" : null,
      view: kind === "line" ? "lines" : "standalone",
    })

  const focusLine = (
    line: GraphAchievementLine | null,
    stayOnControls = false,
  ) => {
    if (busy || pick) {
      return
    }

    const keepSelection = line
      ? line.id === editingLineId ||
        (activeAchievement &&
          line.achievementIds.includes(activeAchievement.id))
      : !activeLine || (dirty && !missing)
    const targetView = line && view === "standalone" ? "lines" : view

    if (!keepSelection) {
      select({
        selection: null,
        lineId: line?.id ?? null,
        view: targetView,
        catalog: catalog.kind === "line" ? "achievement" : undefined,
        stayOnControls,
      })

      return
    }

    changeView(targetView, line?.id ?? null)

    if (catalog.kind === "line") {
      changeCatalog("achievement")
    }
  }

  const viewLine = (id: LineId) => {
    if (busy) {
      return
    }

    if (editingLineId === id) {
      setPreviewingLine(showInspector)
      focus.focusWorkspace({ origin: id })
    } else if (id !== "draft") {
      select({
        selection: { kind: "line", id, browseOnly: true },
        catalog: "line",
      })
    }
  }

  const inspectorDestination = (id = selection?.id): SelectionChange => ({
    selection:
      selection && isDefined(id)
        ? { ...selection, id, browseOnly: true }
        : null,
    lineId: lineId === "draft" ? id : undefined,
  })

  const selectFromGraph = (id: number) => {
    if (!pick) {
      const browseOnly = !isDesktop && activeAchievement?.id !== id
      select({
        selection: { kind: "achievement", id, browseOnly },
        catalog: "achievement",
      })

      return
    }

    if (
      busy ||
      (pick.kind === "prerequisite" && id === activeAchievement?.id)
    ) {
      return
    }

    const ids = pick.ids.includes(id)
      ? pick.ids.filter((picked) => picked !== id)
      : [...pick.ids, id]
    pick.onChange(ids)
    setPick({ ...pick, ids })
  }

  return {
    graph,
    model,
    focus,
    busy,
    isDesktop,
    dirty,
    selection,
    select,
    start,
    creating,
    view,
    changeView,
    focusLine,
    viewLine,
    showGraph,
    showInspector,
    inspecting,
    showLinePreview,
    pick,
    finishPicking,
    selectFromGraph,
    filterPick: (filter: Partial<PickFilter>) => {
      if (pick) {
        setPick({ ...pick, ...filter })
      }
    },
    catalog,
    changeCatalog,
    searchCatalog: (search: string) => setCatalog({ ...catalog, search }),
    inspector: {
      openingDraft,
      section,
      onDraftChange,
      setSection: (next: AchievementSection) => {
        setSection(next)
        setPick(null)
      },
      onPick: (next: GraphPick | null) => {
        setPick(next && { ...next, search: "" })

        if (next) {
          focus.focusWorkspace({})
        }
      },
      onClose: () => select(inspectorDestination()),
      onDiscard: () => applySelection(inspectorDestination()),
      onSaved: (id?: number) => applySelection(inspectorDestination(id)),
      onDeleted: () =>
        applySelection({
          selection: null,
          lineId: activeLine?.id === lineId ? null : undefined,
        }),
      returnToLine: (checkpoint?: number) => {
        setPreviewingLine(false)
        focus.focusInspector(isDefined(checkpoint), checkpoint)
      },
    },
    confirmation: {
      pending: pending !== null,
      onCancel: () => {
        setPending(null)

        if (inspecting) {
          focus.focusInspector()
        } else {
          focus.focusWorkspace({})
        }
      },
      onDiscard: () => pending && applySelection(pending),
    },
  }
}
