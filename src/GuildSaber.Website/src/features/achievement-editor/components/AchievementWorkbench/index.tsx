import { useIsMutating } from "@tanstack/react-query"
import { CircleAlert, Library } from "lucide-react"
import {
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from "react"
import { toast } from "sonner"
import { useMediaQuery } from "usehooks-ts"
import type {
  AchievementLineDefinition,
  ContextId,
  Item,
  PlayerId,
  SaveAchievement,
} from "@/client"
import type { GraphPick } from "@/features/achievement-editor/components/InspectorControls"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import type {
  AchievementSection,
  EditorDraft,
  InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import type { AchievementDraft } from "@/features/achievement-editor/utils/achievementDraft"
import { SidebarPortal, useCloseSidebarPortal } from "@/components/SideBar"
import { Button } from "@/components/ui/button"
import { AchievementInspector } from "@/features/achievement-editor/components/AchievementInspector"
import { AchievementLines } from "@/features/achievement-editor/components/AchievementWorkbench/AchievementLines"
import {
  DiscardEditorChangesDialog,
  type EditorNavigationBlocker,
} from "@/features/achievement-editor/components/AchievementWorkbench/DiscardEditorChangesDialog"
import { EditorHeader } from "@/features/achievement-editor/components/AchievementWorkbench/EditorHeader"
import { GraphCatalog } from "@/features/achievement-editor/components/AchievementWorkbench/GraphCatalog"
import { StandaloneAchievements } from "@/features/achievement-editor/components/AchievementWorkbench/StandaloneAchievements"
import {
  GraphCanvas,
  type GraphCanvasHandle,
} from "@/features/achievement-editor/components/GraphCanvas"
import {
  LineInspector,
  type LineInspectorHandle,
} from "@/features/achievement-editor/components/LineInspector"
import { ProfileInspector } from "@/features/achievement-editor/components/ProfileInspector"
import {
  achievementViews,
  type AchievementView,
} from "@/features/achievement-editor/graph/achievementViews"
import {
  useAchievementGraphMutations,
  type AchievementGraphConfiguration,
} from "@/features/achievement-editor/hooks/useAchievementGraph"
import { useAchievementGraphModel } from "@/features/achievement-editor/hooks/useAchievementGraphModel"
import { cn } from "@/lib/utils"
import "./achievementWorkbench.css"

type LineId = GraphAchievementLine["id"]

interface Selection {
  kind: "achievement" | "line" | "profile"
  browseOnly?: boolean
  originLineId?: LineId
  id?: number
}

interface SelectionChange {
  selection: Selection | null
  section?: AchievementSection
  catalog?: "achievement" | "line"
  lineId?: LineId | null
  focusCheckpoints?: boolean
  stayOnControls?: boolean
  recenter?: boolean
  view?: AchievementView
  appendCheckpoint?: number
}

function selectionTarget(
  workspace: HTMLElement | null,
  lineId?: LineId,
  achievementId?: number,
) {
  const line =
    lineId === undefined
      ? null
      : workspace?.querySelector<HTMLElement>(`[data-line-id="${lineId}"]`)

  if (achievementId === undefined) {
    return line
  }

  // A checkpoint can occur in more than one line.
  const selector = `[data-achievement-id="${achievementId}"]`

  return (
    line?.closest("section")?.querySelector<HTMLElement>(selector) ??
    workspace?.querySelector<HTMLElement>(selector)
  )
}

export const AchievementWorkbench = ({
  contextId,
  playerId,
  accessKey,
  graph,
  refreshError,
  draft,
  blocker,
  onRetry,
  onDraftChange,
  onBusyChange,
}: {
  contextId: ContextId
  playerId: PlayerId
  accessKey: string
  graph: AchievementGraphConfiguration
  refreshError: Error | null
  draft: EditorDraft | null
  blocker: EditorNavigationBlocker
  onRetry: () => void
  onDraftChange: (draft: EditorDraft | null) => void
  onBusyChange: (busy: boolean) => void
}) => {
  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const showSuccess = (message: string) =>
    toast.success(message, {
      position: isDesktop ? "top-center" : "bottom-center",
    })
  const closeSidebarPortal = useCloseSidebarPortal()
  const mutations = useAchievementGraphMutations(contextId, playerId, accessKey)
  const uploadingCover =
    useIsMutating({ mutationKey: ["achievement-cover", contextId] }) > 0
  const busy =
    mutations.saveAchievement.isPending ||
    mutations.deleteAchievement.isPending ||
    mutations.saveLine.isPending ||
    mutations.deleteLine.isPending ||
    mutations.saveMainLine.isPending ||
    mutations.saveProfileItems.isPending ||
    uploadingCover
  useLayoutEffect(() => onBusyChange(busy), [busy, onBusyChange])

  const [openingDraft, setOpeningDraft] = useState(draft)
  const [selection, setSelection] = useState<Selection | null>(
    () =>
      draft && {
        kind: draft.kind,
        id: draft.kind === "profile" ? undefined : draft.id,
      },
  )
  const [lineId, setLineId] = useState<LineId | null>(
    draft?.kind === "line" ? (draft.id ?? "draft") : null,
  )
  const [view, setView] = useState<AchievementView>(() => {
    if (draft?.kind === "line") {
      return "lines"
    }

    if (
      draft?.kind === "achievement" &&
      !graph.lines.some(
        (line) =>
          draft.id !== undefined && line.achievementIds.includes(draft.id),
      )
    ) {
      return "standalone"
    }

    return graph.lines.length ? "lines" : "standalone"
  })
  const [linePreview, setLinePreview] =
    useState<AchievementLineDefinition | null>(null)
  const [previewingLine, setPreviewingLine] = useState(false)
  const [section, setSection] = useState<AchievementSection>(() =>
    draft?.kind === "achievement" ? draft.section : "details",
  )
  const [catalog, setCatalog] = useState<"achievement" | "line">(() =>
    draft?.kind === "line" ? "line" : "achievement",
  )
  const [search, setSearch] = useState("")
  const dirty = draft !== null
  const [workspaceFocus, setWorkspaceFocus] = useState<{
    origin?: LineId
    achievementId?: number
  } | null>(null)
  const [pendingSelection, setPendingSelection] =
    useState<SelectionChange | null>(null)
  const [pick, setPick] = useState<GraphPick | null>(null)
  const [pickFilter, setPickFilter] = useState<{
    lineId?: LineId
    search: string
  }>({ search: "" })
  const inspector = useRef<HTMLElement>(null)
  const checkpointSection = useRef<HTMLElement>(null)
  const viewport = useRef<HTMLDivElement>(null)
  const graphCanvas = useRef<GraphCanvasHandle>(null)
  const lineInspector = useRef<LineInspectorHandle>(null)

  const [coverRevisions, setCoverRevisions] = useState<Record<number, number>>(
    {},
  )
  const [lineCoverRevisions, setLineCoverRevisions] = useState<
    Record<number, number>
  >({})
  const activeAchievement =
    selection?.kind === "achievement"
      ? graph.achievements.find(({ id }) => selection.id === id)
      : undefined
  const activeLine =
    selection?.kind === "line"
      ? graph.lines.find(({ id }) => selection.id === id)
      : undefined
  const showAchievement =
    selection?.kind === "achievement" &&
    (activeAchievement !== undefined || selection.id === undefined)
  const showLine =
    selection?.kind === "line" &&
    (activeLine !== undefined || selection.id === undefined)
  const editingLineId = showLine ? (activeLine?.id ?? "draft") : undefined
  const selectionMissing =
    selection?.id !== undefined && !activeAchievement && !activeLine
  const showInspector = Boolean(selection && !selection.browseOnly)
  const showLinePreview = previewingLine && showLine
  const activePick = selectionMissing ? null : pick
  const inspectingOnMobile = showInspector && !activePick && !showLinePreview
  const hasUnsavedChanges = dirty && !selectionMissing
  const mainLineId = graph.profile.mainLineId ?? null
  const { achievements, graphLines, achievementChoices, categoryChoices } =
    useAchievementGraphModel(graph, {
      editingLineId,
      linePreview,
      coverRevisions,
      lineCoverRevisions,
    })
  const focusedLine = graphLines.find((line) => line.id === lineId)

  const views = useMemo(
    () => achievementViews(achievements, graphLines),
    [achievements, graphLines],
  )

  // Removing the last prerequisite can move the edited achievement out of the graph.
  if (
    workspaceFocus?.achievementId !== undefined &&
    view === "prerequisites" &&
    !focusedLine
  ) {
    const destination = views.viewFor(workspaceFocus.achievementId, view)

    if (destination !== view) {
      setView(destination)
    }
  }

  const lastCheckpoint = linePreview?.achievementIds.at(-1)
  const addedCheckpoint =
    lastCheckpoint !== undefined &&
    !activeLine?.achievementIds.includes(lastCheckpoint)
      ? lastCheckpoint
      : undefined
  const showGraph = view === "prerequisites" || Boolean(activePick)
  const revealSelection = useCallback(() => {
    if (showGraph) {
      graphCanvas.current?.centerSelection()

      return
    }

    const origin = selection?.originLineId ?? lineId ?? editingLineId
    const target = selectionTarget(
      viewport.current,
      origin,
      activeAchievement?.id,
    )
    const row = activeAchievement ? target : target?.closest("section")
    row?.scrollIntoView({
      block: "nearest",
      inline: "nearest",
      behavior: "instant",
    })
  }, [
    activeAchievement,
    editingLineId,
    showGraph,
    lineId,
    selection?.originLineId,
  ])

  useLayoutEffect(() => {
    if (!showGraph && (isDesktop || !showInspector || showLinePreview)) {
      revealSelection()
    }
  }, [
    revealSelection,
    showGraph,
    isDesktop,
    showInspector,
    showLinePreview,
    view,
  ])

  const saveAchievementDraft = useCallback(
    (state: InspectorDraft<AchievementDraft> | null) => {
      onDraftChange(
        state
          ? { kind: "achievement", id: selection?.id, section, state }
          : null,
      )
    },
    [onDraftChange, section, selection?.id],
  )
  const saveLineDraft = useCallback(
    (state: InspectorDraft<AchievementLineDefinition> | null) => {
      onDraftChange(state ? { kind: "line", id: selection?.id, state } : null)
    },
    [onDraftChange, selection?.id],
  )

  const saveProfileDraft = useCallback(
    (state: InspectorDraft<Item[]> | null) =>
      onDraftChange(state ? { kind: "profile", state } : null),
    [onDraftChange],
  )

  // A save can resolve before React has re-enabled the workspace buttons.
  useLayoutEffect(() => {
    if (busy || !workspaceFocus) {
      return
    }

    const { origin, achievementId } = workspaceFocus

    const frame = requestAnimationFrame(() => {
      if (!isDesktop) {
        viewport.current?.scrollIntoView({ block: "start" })
      }

      const target =
        selectionTarget(viewport.current, origin, achievementId) ??
        viewport.current
      target?.focus({ preventScroll: true })
      setWorkspaceFocus(null)
    })

    return () => cancelAnimationFrame(frame)
  }, [busy, workspaceFocus, isDesktop])

  const focusInspector = useCallback(
    (focusCheckpoints = false, addedId?: number) => {
      const focus = () => {
        if (!isDesktop && !focusCheckpoints) {
          window.scrollTo({ top: 0, behavior: "instant" })
        }

        const target = focusCheckpoints
          ? checkpointSection.current
          : inspector.current
        const name = isDesktop
          ? target?.querySelector<HTMLInputElement>("input[data-new-name]")
          : null
        const destination = name ?? target
        destination?.focus({ preventScroll: true })

        if (focusCheckpoints) {
          const added = target?.querySelector<HTMLElement>(
            `[data-checkpoint-id="${addedId}"]`,
          )
          added?.focus({ preventScroll: true })
          const checkpoint = added ?? target
          checkpoint?.scrollIntoView({ block: "nearest" })
        }
      }

      if (!closeSidebarPortal(focus)) {
        requestAnimationFrame(focus)
      }
    },
    [closeSidebarPortal, isDesktop],
  )

  const finishPicking = useCallback(() => {
    setPick(null)
    focusInspector(pick?.kind === "checkpoint")
  }, [focusInspector, pick?.kind])

  useEffect(() => {
    if (!activePick) {
      return
    }

    const cancel = (event: KeyboardEvent) => {
      if (
        event.key === "Escape" &&
        !event.defaultPrevented &&
        !(
          event.target instanceof Element &&
          event.target.closest('[role="dialog"], [role="alertdialog"]')
        )
      ) {
        finishPicking()
      }
    }
    window.addEventListener("keydown", cancel)

    return () => window.removeEventListener("keydown", cancel)
  }, [activePick, finishPicking])

  const applySelection = ({
    selection: next,
    section: nextSection = "details",
    catalog: nextCatalog,
    lineId: nextLineId,
    focusCheckpoints,
    stayOnControls,
    view: nextView,
    appendCheckpoint,
  }: SelectionChange) => {
    setPick(null)
    setLinePreview(null)
    setPreviewingLine(false)
    setPendingSelection(null)
    setSelection(next)
    setSection(nextSection)

    if (appendCheckpoint !== undefined) {
      const line = graph.lines.find(({ id }) => id === next?.id)
      const baseline = {
        name: line?.name ?? "",
        achievementIds: line?.achievementIds ?? [],
      }
      const value = {
        ...baseline,
        achievementIds: [...baseline.achievementIds, appendCheckpoint],
      }
      setOpeningDraft({
        kind: "line",
        id: next?.id,
        state: { baseline, value },
      })
    } else {
      setOpeningDraft(null)
    }

    onDraftChange(null)

    if (linePreview && next?.kind === "achievement" && next.id !== undefined) {
      // Leaving a line draft removes its preview, so navigate using the saved checkpoints.
      setView(views.viewFor(next.id, nextView ?? view, graph.lines))
    } else if (nextView) {
      setView(nextView)
    }

    if (nextLineId !== undefined) {
      setLineId(nextLineId)
    } else if (
      lineId === "draft" &&
      !(next?.kind === "line" && next.id === undefined)
    ) {
      setLineId(null)
    }

    if (nextCatalog) {
      setCatalog(nextCatalog)
      setSearch("")
    }

    if (next?.browseOnly) {
      if (!stayOnControls) {
        setWorkspaceFocus({
          origin:
            next.kind === "line"
              ? next.id
              : (next.originLineId ?? nextLineId ?? lineId ?? undefined),
          achievementId: next.kind === "achievement" ? next.id : undefined,
        })
      }

      return
    }

    if (next) {
      if (next.kind !== "achievement" || next.id === undefined || !isDesktop) {
        focusInspector(
          focusCheckpoints,
          focusCheckpoints ? appendCheckpoint : undefined,
        )
      }
    } else if (!stayOnControls) {
      setWorkspaceFocus({})
    }
  }

  const select = (next: SelectionChange) => {
    if (busy) {
      return
    }

    if (
      next.selection &&
      Boolean(next.selection.browseOnly) === Boolean(selection?.browseOnly) &&
      next.selection.kind === selection?.kind &&
      next.selection.id === selection.id
    ) {
      if (next.view) {
        setView(next.view)
      }

      if (next.lineId !== undefined) {
        setLineId(next.lineId)
      }

      if (next.catalog) {
        setCatalog(next.catalog)
        setSearch("")
      }

      setSelection(next.selection)
      setSection(next.section ?? "details")
      setPick(null)
      setPreviewingLine(false)

      if (next.recenter) {
        requestAnimationFrame(revealSelection)
      }

      if (!next.selection.browseOnly) {
        focusInspector(next.focusCheckpoints)
      }

      return
    }

    if (hasUnsavedChanges) {
      setPendingSelection(next)
    } else {
      applySelection(next)
    }
  }

  const selectFromGraph = (id: number) => {
    if (activePick) {
      if (
        !busy &&
        !(activePick.kind === "prerequisite" && id === activeAchievement?.id)
      ) {
        const ids = activePick.ids.includes(id)
          ? activePick.ids.filter((picked) => picked !== id)
          : [...activePick.ids, id]
        activePick.onChange(ids)
        setPick({ ...activePick, ids })
      }

      return
    }

    const browseOnly = !isDesktop && activeAchievement?.id !== id
    select({
      selection: { kind: "achievement", id, browseOnly },
      catalog: "achievement",
    })
  }

  const pickFromGraph = (draftPick: GraphPick | null) => {
    setPick(draftPick)

    if (draftPick) {
      setPickFilter({ search: "" })
      setWorkspaceFocus({})
    }
  }

  const createKind = view === "lines" ? "line" : "achievement"
  const creating = selection?.id === undefined ? selection?.kind : undefined
  const start = (kind: typeof catalog) => {
    select({
      selection: { kind },
      catalog: kind,
      lineId: kind === "line" ? "draft" : null,
      view: kind === "line" ? "lines" : "standalone",
    })
  }

  const focusLine = (
    line: GraphAchievementLine | null,
    stayOnControls = false,
  ) => {
    if (busy || activePick) {
      return
    }

    const keepSelection = line
      ? line.id === editingLineId ||
        (activeAchievement &&
          line.achievementIds.includes(activeAchievement.id))
      : !activeLine || hasUnsavedChanges

    const targetView = line && view === "standalone" ? "lines" : view

    if (keepSelection) {
      setView(targetView)
      setLineId(line?.id ?? null)

      if (catalog === "line") {
        setCatalog("achievement")
        setSearch("")
      }
    } else {
      select({
        selection: null,
        lineId: line?.id ?? null,
        view: targetView,
        catalog: catalog === "line" ? "achievement" : undefined,
        stayOnControls,
      })
    }
  }

  const editLine = (id: LineId, focus?: "checkpoints") =>
    select({
      selection: { kind: "line", id: id === "draft" ? undefined : id },
      catalog: "line",
      lineId: id,
      focusCheckpoints: focus === "checkpoints",
    })

  const addToLine = (achievementId: number, id?: number) => {
    if (editingLineId === (id ?? "draft") && lineInspector.current) {
      lineInspector.current.addCheckpoint(achievementId)
      setView("lines")
      setPreviewingLine(false)
      focusInspector(true, achievementId)

      return
    }

    select({
      selection: { kind: "line", id },
      catalog: "line",
      lineId: id ?? "draft",
      view: "lines",
      focusCheckpoints: id !== undefined,
      appendCheckpoint: achievementId,
    })
  }

  const viewLine = (id: LineId) => {
    if (busy) {
      return
    }

    if (editingLineId === id) {
      setPreviewingLine(showInspector)
      setWorkspaceFocus({ origin: id })
    } else if (id !== "draft") {
      select({
        selection: { kind: "line", id, browseOnly: true },
        catalog: "line",
      })
    }
  }

  const inspectorDestination = (id = selection?.id): SelectionChange => ({
    selection:
      selection && id !== undefined
        ? { ...selection, id, browseOnly: true }
        : null,
    lineId: lineId === "draft" ? id : undefined,
  })

  const closeInspector = () => select(inspectorDestination())
  const discardChanges = () => applySelection(inspectorDestination())

  const saveAchievement = async (body: SaveAchievement) => {
    const saved = await mutations.saveAchievement.mutateAsync({
      id: activeAchievement?.id,
      body,
    })
    applySelection(inspectorDestination(saved.id))
    showSuccess(activeAchievement ? "Achievement saved" : "Achievement created")
  }

  const saveLine = async (body: AchievementLineDefinition) => {
    const saved = await mutations.saveLine.mutateAsync({
      id: activeLine?.id,
      body,
    })
    applySelection(inspectorDestination(saved.id))
    showSuccess(activeLine ? "Line saved" : "Line created")
  }

  const saveProfile = async (items: Item[]) => {
    await mutations.saveProfileItems.mutateAsync(items)
    applySelection(inspectorDestination())
    showSuccess("Profile defaults saved")
  }

  const deleteSelected = async () => {
    if (activeAchievement) {
      await mutations.deleteAchievement.mutateAsync(activeAchievement.id)
    } else if (activeLine) {
      await mutations.deleteLine.mutateAsync(activeLine.id)
    } else {
      return
    }

    applySelection({
      selection: null,
      lineId: activeLine?.id === lineId ? null : undefined,
    })
    showSuccess(activeAchievement ? "Achievement deleted" : "Line deleted")
  }

  const openAchievement = (id: number, originLineId?: LineId) =>
    select({
      selection: { kind: "achievement", id, originLineId },
      catalog: "achievement",
      lineId: null,
    })

  return (
    <>
      <EditorHeader
        view={view}
        lineCount={graphLines.length}
        standaloneCount={views.standalone.length}
        busy={busy}
        picking={Boolean(activePick)}
        hideOnMobile={showInspector && !showLinePreview}
        onChange={(next) => {
          setView(next)
          setLineId(null)
        }}
        onReturnToLine={
          showLinePreview
            ? () => {
                setPreviewingLine(false)
                focusInspector()
              }
            : undefined
        }
        onCreate={creating === createKind ? undefined : () => start(createKind)}
      />

      {refreshError && (
        <div
          role="status"
          className="flex flex-wrap items-center gap-2 rounded-md border border-destructive/35 bg-destructive/8 px-3 py-1.5 text-xs"
        >
          <CircleAlert className="size-4 text-destructive" />
          <span>
            Could not refresh the configuration. The editor may be out of date.
          </span>
          <Button
            type="button"
            variant="ghost"
            size="xs"
            className="ml-auto"
            onClick={onRetry}
          >
            Retry
          </Button>
        </div>
      )}

      <SidebarPortal title="Achievement catalog" icon={Library}>
        <GraphCatalog
          inDrawer={!isDesktop}
          achievements={achievements}
          lines={graph.lines}
          selectedLine={
            activePick
              ? graph.lines.find(({ id }) => id === pickFilter.lineId)
              : focusedLine
          }
          mainLineId={mainLineId}
          catalog={activePick ? "achievement" : catalog}
          pickedIds={activePick?.ids}
          excludedId={
            activePick?.kind === "prerequisite"
              ? activeAchievement?.id
              : undefined
          }
          onFinishPicking={finishPicking}
          onCreate={
            creating === catalog || (isDesktop && catalog === createKind)
              ? undefined
              : () => start(catalog)
          }
          onOpenProfile={() => select({ selection: { kind: "profile" } })}
          viewingProfile={selection?.kind === "profile"}
          onFocusLine={(line) => {
            if (activePick) {
              setPickFilter((filter) => ({ ...filter, lineId: line?.id }))
            } else {
              focusLine(line, true)
            }
          }}
          selectedId={selection?.kind === catalog ? selection.id : undefined}
          search={activePick ? pickFilter.search : search}
          busy={busy}
          onCatalogChange={(kind) => {
            setCatalog(kind)
            setSearch("")
          }}
          onSearch={(value) =>
            activePick
              ? setPickFilter((filter) => ({ ...filter, search: value }))
              : setSearch(value)
          }
          onSelect={(id) =>
            activePick
              ? selectFromGraph(id)
              : select({
                  selection: { kind: catalog, id },
                  lineId: catalog === "line" ? id : undefined,
                  view: catalog === "line" ? "lines" : views.viewFor(id, view),
                  recenter: true,
                })
          }
        />
      </SidebarPortal>

      <div
        data-inspecting={inspectingOnMobile || undefined}
        className={cn(
          "achievement-editor-workspace grid min-h-0 min-w-0 flex-1 grid-cols-1 gap-3",
          showInspector &&
            "lg:grid-cols-[minmax(0,1fr)_18.75rem] xl:grid-cols-[minmax(0,1fr)_21rem]",
        )}
      >
        <div
          ref={viewport}
          tabIndex={-1}
          aria-label="Achievement workspace"
          className={cn(
            "min-h-0 min-w-0 overflow-hidden rounded-xl border bg-card",
            inspectingOnMobile && "max-lg:hidden",
          )}
        >
          {showGraph && (
            <GraphCanvas
              ref={graphCanvas}
              achievements={
                activePick || focusedLine ? achievements : views.prerequisites
              }
              layoutLines={
                activePick?.kind === "checkpoint" ? graph.lines : graphLines
              }
              selectedAchievementId={activeAchievement?.id ?? null}
              focusedLine={focusedLine}
              editingLineId={editingLineId}
              onSelectAchievement={selectFromGraph}
              onSelectPrerequisites={
                showAchievement && showInspector && section === "prerequisites"
                  ? undefined
                  : (id) =>
                      select({
                        selection: { kind: "achievement", id },
                        catalog: "achievement",
                        section: "prerequisites",
                      })
              }
              onFocusLine={focusLine}
              onEditLine={editLine}
              onNavigateLineStart={viewLine}
              onNavigateCheckpoint={(id) =>
                select({
                  selection: { kind: "achievement", id, browseOnly: true },
                  catalog: "achievement",
                  stayOnControls: true,
                })
              }
              pickingAchievement={activePick?.kind}
              pickedAchievementIds={activePick?.ids}
              onFinishPicking={finishPicking}
              className="h-full"
            />
          )}
          {!showGraph && view === "lines" && (
            <AchievementLines
              lines={graphLines}
              byId={views.byId}
              addedId={addedCheckpoint}
              mainLineId={mainLineId}
              editingLineId={editingLineId}
              selectedId={activeAchievement?.id}
              busy={busy}
              onEdit={openAchievement}
              onEditLine={editLine}
              onViewGraph={(line) => {
                setLineId(line.id)
                setView("prerequisites")
              }}
              onCreate={() => start("line")}
            />
          )}
          {!showGraph && view === "standalone" && (
            <StandaloneAchievements
              achievements={views.standalone}
              lines={graphLines}
              selectedId={activeAchievement?.id}
              busy={busy}
              onEdit={openAchievement}
              onViewPrerequisites={(id) =>
                select({
                  selection: { kind: "achievement", id, browseOnly: true },
                  lineId: null,
                  catalog: "achievement",
                  view: "prerequisites",
                })
              }
              onAddToLine={addToLine}
              onCreate={
                creating === "achievement"
                  ? undefined
                  : () => start("achievement")
              }
            />
          )}
        </div>

        {showInspector && (
          <aside
            ref={inspector}
            tabIndex={-1}
            aria-label="Editor inspector"
            className={cn(
              "achievement-editor-inspector flex min-h-0 min-w-0 flex-col overflow-clip rounded-xl border bg-card",
              !inspectingOnMobile && "max-lg:hidden",
            )}
          >
            {selection?.kind === "profile" && (
              <ProfileInspector
                profile={graph.profile}
                lines={graph.lines}
                achievements={achievementChoices}
                busy={busy}
                initialDraft={
                  openingDraft?.kind === "profile"
                    ? openingDraft.state
                    : undefined
                }
                onDraftChange={saveProfileDraft}
                onClose={closeInspector}
                onDiscard={discardChanges}
                onSave={saveProfile}
              />
            )}
            {selectionMissing && (
              <div className="grid gap-3 p-4" role="status">
                <h2 className="flex items-center gap-2 text-sm font-semibold">
                  <CircleAlert className="size-4 text-destructive" /> Selected
                  item unavailable
                </h2>
                <p className="text-xs leading-relaxed text-muted-foreground">
                  This item has been removed from the context.
                  {dirty && " Edits to this item could not be saved."}
                </p>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  disabled={busy}
                  onClick={() => applySelection({ selection: null })}
                >
                  Close inspector
                </Button>
              </div>
            )}
            {showAchievement ? (
              <AchievementInspector
                key={activeAchievement?.id ?? "new-achievement"}
                achievement={activeAchievement}
                coverRevision={
                  activeAchievement && coverRevisions[activeAchievement.id]
                }
                choices={achievementChoices.filter(
                  (choice) => choice.id !== activeAchievement?.id,
                )}
                categories={categoryChoices}
                section={section}
                setSection={(next) => {
                  setSection(next)
                  setPick(null)
                }}
                busy={busy}
                pick={activePick}
                onPick={pickFromGraph}
                onClose={closeInspector}
                onDiscard={discardChanges}
                initialDraft={
                  openingDraft?.kind === "achievement" &&
                  openingDraft.id === selection.id
                    ? openingDraft.state
                    : undefined
                }
                onDraftChange={saveAchievementDraft}
                onSave={saveAchievement}
                onCoverUploaded={(id, revision) =>
                  setCoverRevisions((current) => ({
                    ...current,
                    [id]: revision,
                  }))
                }
                onDelete={activeAchievement ? deleteSelected : undefined}
              />
            ) : (
              showLine && (
                <LineInspector
                  ref={lineInspector}
                  key={activeLine?.id ?? "new-line"}
                  line={activeLine}
                  contextId={contextId}
                  choices={achievementChoices}
                  checkpointSectionRef={checkpointSection}
                  isMain={activeLine?.id === mainLineId}
                  busy={busy}
                  pick={activePick}
                  onPick={pickFromGraph}
                  onPreview={setLinePreview}
                  onViewLine={() => {
                    if (editingLineId !== undefined) {
                      setView("lines")
                      setLineId(editingLineId)
                      viewLine(editingLineId)
                    }
                  }}
                  onClose={closeInspector}
                  onDiscard={discardChanges}
                  initialDraft={
                    openingDraft?.kind === "line" &&
                    openingDraft.id === selection.id
                      ? openingDraft.state
                      : undefined
                  }
                  onDraftChange={saveLineDraft}
                  onSave={saveLine}
                  coverRevision={
                    activeLine && lineCoverRevisions[activeLine.id]
                  }
                  onCoverUploaded={(id, revision) =>
                    setLineCoverRevisions((current) => ({
                      ...current,
                      [id]: revision,
                    }))
                  }
                  onDelete={activeLine ? deleteSelected : undefined}
                  onToggleMain={
                    activeLine
                      ? async () => {
                          const main = activeLine.id !== mainLineId
                          await mutations.saveMainLine.mutateAsync({
                            mainLineId: main ? activeLine.id : null,
                            expectedMainLineId: mainLineId,
                          })
                          showSuccess(
                            main
                              ? `${activeLine.name} is now the main line.`
                              : "This context now has no main line.",
                          )
                        }
                      : undefined
                  }
                  onSelectAchievement={(id) =>
                    select({
                      selection: { kind: "achievement", id },
                      catalog: "achievement",
                      view: views.viewFor(id, view),
                    })
                  }
                />
              )
            )}
          </aside>
        )}
      </div>

      <DiscardEditorChangesDialog
        busy={busy}
        dirty={dirty}
        blocker={blocker}
        pending={pendingSelection !== null}
        onCancel={() => setPendingSelection(null)}
        onDiscard={() => pendingSelection && applySelection(pendingSelection)}
      />
    </>
  )
}
