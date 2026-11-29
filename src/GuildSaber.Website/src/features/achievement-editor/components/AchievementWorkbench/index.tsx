import type { AchievementLineDefinition, ContextId, Item, PlayerId, SaveAchievement } from "@/client"
import { SidebarPortal, useCloseSidebarPortal } from "@/components/SideBar"
import { Button } from "@/components/ui/button"
import type { AchievementDraft } from "@/features/achievement-editor/achievementDraft"
import { AchievementInspector } from "@/features/achievement-editor/components/AchievementInspector"
import { DiscardEditorChangesDialog } from "@/features/achievement-editor/components/AchievementWorkbench/DiscardEditorChangesDialog"
import { GraphCatalog } from "@/features/achievement-editor/components/AchievementWorkbench/GraphCatalog"
import { GraphCanvas, type GraphCanvasHandle } from "@/features/achievement-editor/components/GraphCanvas"
import type { GraphPick } from "@/features/achievement-editor/components/InspectorControls"
import { LineInspector } from "@/features/achievement-editor/components/LineInspector"
import { ProfileInspector } from "@/features/achievement-editor/components/ProfileInspector"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import {
  useAchievementGraphMutations,
  type AchievementGraphConfiguration,
} from "@/features/achievement-editor/hooks/useAchievementGraph"
import { useAchievementGraphModel } from "@/features/achievement-editor/hooks/useAchievementGraphModel"
import type {
  AchievementSection,
  EditorDraft,
  InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import { cn } from "@/lib/utils"
import { useIsMutating } from "@tanstack/react-query"
import { CircleAlert, Library } from "lucide-react"
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react"
import type { Blocker } from "react-router"
import { toast } from "sonner"
import { useMediaQuery } from "usehooks-ts"
import "./achievementWorkbench.css"

type LineId = GraphAchievementLine["id"]

interface Selection {
  kind: "achievement" | "line" | "profile"
  browseOnly?: boolean
  id?: number
}

interface SelectionChange {
  selection: Selection | null
  section?: AchievementSection
  catalog?: "achievement" | "line"
  lineId?: LineId | null
  focusCheckpoints?: boolean
  focusLineOrigin?: LineId
  stayOnControls?: boolean
  recenter?: boolean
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
  blocker: Blocker
  onRetry: () => void
  onDraftChange: (draft: EditorDraft | null) => void
  onBusyChange: (busy: boolean) => void
}) => {
  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const closeSidebarPortal = useCloseSidebarPortal()
  const mutations = useAchievementGraphMutations(contextId, playerId, accessKey)
  const uploadingCover = useIsMutating({ mutationKey: ["achievement-cover", contextId] }) > 0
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
    () => draft && { kind: draft.kind, id: draft.kind === "profile" ? undefined : draft.id },
  )
  const [lineId, setLineId] = useState<LineId | null>(() => {
    if (draft?.kind === "line") {
      return draft.id ?? "draft"
    }

    if (graph.achievements.some((achievement) => achievement.prerequisiteGroups.length > 0)) {
      return null
    }

    return (
      graph.lines.find((line) => line.id === graph.profile.mainLineId && line.achievementIds.length > 0)?.id ?? null
    )
  })
  const [linePreview, setLinePreview] = useState<AchievementLineDefinition | null>(null)
  const [viewingLineGraph, setViewingLineGraph] = useState(false)
  const [section, setSection] = useState<AchievementSection>(() =>
    draft?.kind === "achievement" ? draft.section : "details",
  )
  const [catalog, setCatalog] = useState<"achievement" | "line">(() =>
    draft?.kind === "line" ? "line" : "achievement",
  )
  const [preferredLineId, setPreferredLineId] = useState<LineId>()
  const [search, setSearch] = useState("")
  const dirty = draft !== null
  const [pendingSelection, setPendingSelection] = useState<SelectionChange | null>(null)
  const [pick, setPick] = useState<GraphPick | null>(null)
  const [pickFilter, setPickFilter] = useState<{ lineId?: LineId; search: string }>({ search: "" })
  const inspector = useRef<HTMLElement>(null)
  const checkpointSection = useRef<HTMLElement>(null)
  const viewport = useRef<HTMLDivElement>(null)
  const graphCanvas = useRef<GraphCanvasHandle>(null)

  const [coverRevisions, setCoverRevisions] = useState<Record<number, number>>({})
  const [lineCoverRevisions, setLineCoverRevisions] = useState<Record<number, number>>({})
  const activeAchievement =
    selection?.kind === "achievement" ? graph.achievements.find(({ id }) => selection.id === id) : undefined
  const activeLine = selection?.kind === "line" ? graph.lines.find(({ id }) => selection.id === id) : undefined
  const showAchievement =
    selection?.kind === "achievement" && (activeAchievement !== undefined || selection.id === undefined)
  const showLine = selection?.kind === "line" && (activeLine !== undefined || selection.id === undefined)
  const editingLineId = showLine ? (activeLine?.id ?? "draft") : undefined
  const selectionMissing = selection?.id !== undefined && !activeAchievement && !activeLine
  const showInspector = Boolean(selection && !selection.browseOnly)
  const showLineGraph = viewingLineGraph && showLine
  const activePick = selectionMissing ? null : pick
  const hasUnsavedChanges = dirty && !selectionMissing
  const mainLineId = graph.profile.mainLineId ?? null
  const { achievements, graphLines, achievementChoices, categoryChoices } = useAchievementGraphModel(graph, {
    editingLineId,
    linePreview,
    coverRevisions,
    lineCoverRevisions,
  })
  const focusedLine = graphLines.find((line) => line.id === lineId)

  const saveAchievementDraft = useCallback(
    (state: InspectorDraft<AchievementDraft> | null) => {
      onDraftChange(state ? { kind: "achievement", id: selection?.id, section, state } : null)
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
    (state: InspectorDraft<Item[]> | null) => onDraftChange(state ? { kind: "profile", state } : null),
    [onDraftChange],
  )

  const returnToGraph = (selector?: string) => {
    requestAnimationFrame(() => {
      if (!isDesktop) {
        viewport.current?.scrollIntoView({ block: "start" })
      }

      const node = selector ? viewport.current?.querySelector<HTMLElement>(selector) : null
      const target = node ?? viewport.current
      target?.focus({ preventScroll: true })
    })
  }

  const focusInspector = useCallback(
    (focusCheckpoints = false) => {
      const focus = () => {
        if (!isDesktop && !focusCheckpoints) {
          window.scrollTo({ top: 0, behavior: "instant" })
        }

        const target = focusCheckpoints ? checkpointSection.current : inspector.current
        target?.focus({ preventScroll: true })

        if (focusCheckpoints) {
          target?.scrollIntoView({ block: "nearest" })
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
        !(event.target instanceof Element && event.target.closest('[role="dialog"], [role="alertdialog"]'))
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
    focusLineOrigin,
    stayOnControls,
  }: SelectionChange) => {
    setPick(null)
    setLinePreview(null)
    setViewingLineGraph(false)
    setPendingSelection(null)
    setSelection(next)
    setSection(nextSection)
    setOpeningDraft(null)
    onDraftChange(null)

    if (nextLineId !== undefined) {
      setLineId(nextLineId)
    } else if (lineId === "draft" && !(next?.kind === "line" && next.id === undefined)) {
      setLineId(null)
    }

    if (nextCatalog) {
      setCatalog(nextCatalog)
      setSearch("")
    }

    if (next?.browseOnly) {
      if (!stayOnControls) {
        returnToGraph(next.kind === "line" ? `[data-line-id="${next.id}"]` : `[data-achievement-id="${next.id}"]`)
      }

      return
    }

    if (next) {
      if (next.kind !== "achievement" || !isDesktop) {
        focusInspector(focusCheckpoints)
      }
    } else if (!stayOnControls) {
      returnToGraph(focusLineOrigin === undefined ? undefined : `[data-line-id="${focusLineOrigin}"]`)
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
      if (next.lineId !== undefined) {
        setLineId(next.lineId)
      }

      if (next.catalog) {
        setCatalog(next.catalog)
        setSearch("")
      }

      setSection(next.section ?? "details")
      setPick(null)
      setViewingLineGraph(false)

      if (next.recenter) {
        graphCanvas.current?.centerSelection()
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
      if (!busy && !(activePick.kind === "prerequisite" && id === activeAchievement?.id)) {
        const ids = activePick.ids.includes(id)
          ? activePick.ids.filter((picked) => picked !== id)
          : [...activePick.ids, id]
        activePick.onChange(ids)
        setPick({ ...activePick, ids })
      }

      return
    }

    const browseOnly = !isDesktop && activeAchievement?.id !== id
    select({ selection: { kind: "achievement", id, browseOnly }, catalog: "achievement" })
  }

  const pickFromGraph = (draftPick: GraphPick | null) => {
    setPick(draftPick)

    if (draftPick) {
      setPickFilter({ search: "" })
      returnToGraph()
    }
  }

  const start = (kind: typeof catalog) => {
    select({ selection: { kind }, catalog: kind, lineId: kind === "line" ? "draft" : null })
  }

  const focusLine = (line: GraphAchievementLine | null, stayOnControls = false) => {
    if (busy || activePick) {
      return
    }

    if (!line) {
      setPreferredLineId(activeAchievement ? focusedLine?.id : undefined)
    }

    const keepSelection = line
      ? line.id === editingLineId || (activeAchievement && line.achievementIds.includes(activeAchievement.id))
      : !activeLine || hasUnsavedChanges

    if (keepSelection) {
      setLineId(line?.id ?? null)

      if (catalog === "line") {
        setCatalog("achievement")
        setSearch("")
      }
    } else {
      select({
        selection: null,
        lineId: line?.id ?? null,
        catalog: catalog === "line" ? "achievement" : undefined,
        stayOnControls,
      })
    }
  }

  const viewLine = (id: LineId) => {
    if (busy) {
      return
    }

    if (editingLineId === id) {
      setViewingLineGraph(showInspector)
      returnToGraph(`[data-line-id="${id}"]`)
    } else if (id !== "draft") {
      select({ selection: { kind: "line", id, browseOnly: true }, catalog: "line" })
    }
  }

  const saveAchievement = async (body: SaveAchievement) => {
    const saved = await mutations.saveAchievement.mutateAsync({ id: activeAchievement?.id, body })
    setOpeningDraft(null)
    onDraftChange(null)
    toast.success(activeAchievement ? "Achievement saved" : "Achievement created", { position: "top-center" })

    if (!activeAchievement) {
      setSelection({ kind: "achievement", id: saved.id })
    }

    setPick(null)

    return saved
  }

  const saveLine = async (body: AchievementLineDefinition) => {
    const saved = await mutations.saveLine.mutateAsync({ id: activeLine?.id, body })
    setOpeningDraft(null)
    onDraftChange(null)
    toast.success(activeLine ? "Line saved" : "Line created", { position: "top-center" })

    if (!activeLine) {
      setSelection({ kind: "line", id: saved.id })
      focusInspector()
    }

    if (lineId === "draft") {
      setLineId(saved.id)
    }

    setLinePreview(null)

    return saved
  }

  const deleteSelected = async () => {
    if (activeAchievement) {
      await mutations.deleteAchievement.mutateAsync(activeAchievement.id)
    } else if (activeLine) {
      await mutations.deleteLine.mutateAsync(activeLine.id)
    } else {
      return
    }

    applySelection({ selection: null, lineId: activeLine?.id === lineId ? null : undefined })
    toast.success(activeAchievement ? "Achievement deleted" : "Line deleted", { position: "top-center" })
  }

  return (
    <>
      <header className="max-lg:sr-only">
        <h1 className="text-2xl font-semibold tracking-tight sm:text-[1.75rem]">Achievement editor</h1>
        <p className="text-muted-foreground mt-1 hidden text-sm lg:block">
          Manage earning requirements and plan ordered achievement lines.
        </p>
      </header>

      {refreshError && (
        <div
          role="status"
          className="border-destructive/35 bg-destructive/8 flex flex-wrap items-center gap-2 rounded-md border px-3 py-1.5 text-xs"
        >
          <CircleAlert className="text-destructive size-4" />
          <span>Could not refresh the configuration. The graph may be out of date.</span>
          <Button type="button" variant="ghost" size="xs" className="ml-auto" onClick={onRetry}>
            Retry
          </Button>
        </div>
      )}

      <SidebarPortal title="Achievement catalog" icon={Library}>
        <GraphCatalog
          achievements={achievements}
          lines={graph.lines}
          selectedLine={activePick ? graph.lines.find(({ id }) => id === pickFilter.lineId) : focusedLine}
          mainLineId={mainLineId}
          catalog={activePick ? "achievement" : catalog}
          pickedIds={activePick?.ids}
          excludedId={activePick?.kind === "prerequisite" ? activeAchievement?.id : undefined}
          onFinishPicking={finishPicking}
          onCreate={() => start(catalog)}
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
            activePick ? setPickFilter((filter) => ({ ...filter, search: value })) : setSearch(value)
          }
          onSelect={(id) =>
            activePick
              ? selectFromGraph(id)
              : select({
                  selection: { kind: catalog, id },
                  lineId: catalog === "line" ? id : undefined,
                  recenter: true,
                })
          }
        />
      </SidebarPortal>

      <div
        data-inspecting={(showInspector && !activePick && !showLineGraph) || undefined}
        className={cn(
          "achievement-editor-workspace grid min-h-0 min-w-0 flex-1 grid-cols-1 gap-3",
          showInspector && "lg:grid-cols-[minmax(0,1fr)_18.75rem] xl:grid-cols-[minmax(0,1fr)_21rem]",
        )}
      >
        <div
          ref={viewport}
          tabIndex={-1}
          aria-label="Achievement graph"
          className={cn(
            "bg-card min-h-0 min-w-0 overflow-hidden rounded-xl border",
            showInspector && !activePick && !showLineGraph && "max-lg:hidden",
          )}
        >
          <GraphCanvas
            ref={graphCanvas}
            achievements={achievements}
            lines={graphLines}
            layoutLines={activePick?.kind === "checkpoint" ? graph.lines : graphLines}
            selectedAchievementId={activeAchievement?.id ?? null}
            focusedLine={focusedLine}
            mainLineId={mainLineId}
            editingLineId={editingLineId}
            onSelectAchievement={selectFromGraph}
            onSelectPrerequisites={(id) =>
              select({ selection: { kind: "achievement", id }, catalog: "achievement", section: "prerequisites" })
            }
            onFocusLine={focusLine}
            preferredLineId={preferredLineId}
            onPreferLine={setPreferredLineId}
            onEditLine={(id, focus) =>
              select({
                selection: { kind: "line", id: id === "draft" ? undefined : id },
                catalog: "line",
                focusCheckpoints: focus === "checkpoints",
              })
            }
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
            onCancelPickAchievement={finishPicking}
            className="h-full"
          />
        </div>

        {showInspector && (
          <aside
            ref={inspector}
            tabIndex={-1}
            aria-label="Editor inspector"
            className={cn(
              "achievement-editor-inspector bg-card flex min-h-0 min-w-0 flex-col overflow-clip rounded-xl border",
              (activePick !== null || showLineGraph) && "max-lg:hidden",
            )}
          >
            {selection?.kind === "profile" && (
              <ProfileInspector
                profile={graph.profile}
                lines={graph.lines}
                achievements={achievementChoices}
                busy={busy}
                initialDraft={openingDraft?.kind === "profile" ? openingDraft.state : undefined}
                onDraftChange={saveProfileDraft}
                onClose={() => select({ selection: null })}
                onSave={mutations.saveProfileItems.mutateAsync}
              />
            )}
            {selectionMissing && (
              <div className="grid gap-3 p-4" role="status">
                <h2 className="flex items-center gap-2 text-sm font-semibold">
                  <CircleAlert className="text-destructive size-4" /> Selected item unavailable
                </h2>
                <p className="text-muted-foreground text-xs leading-relaxed">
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
                coverRevision={activeAchievement && coverRevisions[activeAchievement.id]}
                choices={achievementChoices.filter((choice) => choice.id !== activeAchievement?.id)}
                categories={categoryChoices}
                section={section}
                setSection={(next) => {
                  setSection(next)
                  setPick(null)
                }}
                busy={busy}
                pick={activePick}
                onPick={pickFromGraph}
                onClose={() =>
                  select({
                    selection: activeAchievement
                      ? { kind: "achievement", id: activeAchievement.id, browseOnly: true }
                      : null,
                  })
                }
                initialDraft={
                  openingDraft?.kind === "achievement" && openingDraft.id === selection.id
                    ? openingDraft.state
                    : undefined
                }
                onDraftChange={saveAchievementDraft}
                onSave={saveAchievement}
                onCoverUploaded={(id, revision) => setCoverRevisions((current) => ({ ...current, [id]: revision }))}
                onDelete={activeAchievement ? deleteSelected : undefined}
              />
            ) : (
              showLine && (
                <LineInspector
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
                      setLineId(editingLineId)
                      viewLine(editingLineId)
                    }
                  }}
                  onClose={() =>
                    select({
                      selection: activeLine ? { kind: "line", id: activeLine.id, browseOnly: true } : null,
                      focusLineOrigin: activeLine?.id,
                    })
                  }
                  initialDraft={
                    openingDraft?.kind === "line" && openingDraft.id === selection.id ? openingDraft.state : undefined
                  }
                  onDraftChange={saveLineDraft}
                  onSave={saveLine}
                  coverRevision={activeLine && lineCoverRevisions[activeLine.id]}
                  onCoverUploaded={(id, revision) =>
                    setLineCoverRevisions((current) => ({ ...current, [id]: revision }))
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
                          toast.success(
                            main ? `${activeLine.name} is now the main line.` : "This context now has no main line.",
                            {
                              position: "top-center",
                            },
                          )
                        }
                      : undefined
                  }
                  onSelectAchievement={(id) =>
                    select({ selection: { kind: "achievement", id }, catalog: "achievement" })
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
