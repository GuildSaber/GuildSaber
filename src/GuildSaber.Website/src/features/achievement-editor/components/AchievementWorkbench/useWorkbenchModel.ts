import { useMemo, useState } from "react"
import { isDefined } from "remeda"
import type { AchievementLineDefinition } from "@/client"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import type {
  AchievementSection,
  EditorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import type { AchievementGraphConfiguration } from "@/features/achievement-editor/queries/graph"
import {
  achievementViews,
  type AchievementView,
} from "@/features/achievement-editor/graph/achievementViews"
import { useAchievementGraphModel } from "@/features/achievement-editor/hooks/useAchievementGraphModel"

export type LineId = GraphAchievementLine["id"]

export interface Selection {
  kind: "achievement" | "line" | "profile"
  browseOnly?: boolean
  originLineId?: LineId
  id?: number
}

export type CatalogKind = "achievement" | "line"

export interface SelectionChange {
  selection: Selection | null
  section?: AchievementSection
  catalog?: CatalogKind
  lineId?: LineId | null
  focusCheckpoints?: boolean
  stayOnControls?: boolean
  recenter?: boolean
  view?: AchievementView
  appendCheckpoint?: number
}

function initialView(
  graph: AchievementGraphConfiguration,
  draft: EditorDraft | null,
): AchievementView {
  if (draft?.kind === "line") {
    return "lines"
  }

  if (
    draft?.kind === "achievement" &&
    !graph.lines.some(
      (line) => isDefined(draft.id) && line.achievementIds.includes(draft.id),
    )
  ) {
    return "standalone"
  }

  return graph.lines.length ? "lines" : "standalone"
}

function useCoverRevisions() {
  const [revisions, setRevisions] = useState<Record<number, number>>({})

  const onUpload = (id: number, revision: number) => {
    setRevisions((current) => ({ ...current, [id]: revision }))
  }

  return { revisions, onUpload }
}

export function useWorkbenchModel(
  graph: AchievementGraphConfiguration,
  selection: Selection | null,
  draft: EditorDraft | null,
) {
  const [lineId, setLineId] = useState<LineId | null>(
    draft?.kind === "line" ? (draft.id ?? "draft") : null,
  )
  const [view, setView] = useState(() => initialView(graph, draft))
  const [previewingLine, setPreviewingLine] = useState(false)
  const [linePreview, setLinePreview] =
    useState<AchievementLineDefinition | null>(null)

  const covers = useCoverRevisions()
  const lineCovers = useCoverRevisions()

  const activeAchievement =
    selection?.kind === "achievement"
      ? graph.achievements.find(({ id }) => selection.id === id)
      : undefined
  const activeLine =
    selection?.kind === "line"
      ? graph.lines.find(({ id }) => selection.id === id)
      : undefined
  const mainLineId = graph.profile.mainLineId ?? null
  const lastCheckpoint = linePreview?.achievementIds.at(-1)

  const missing = isDefined(selection?.id) && !activeAchievement && !activeLine

  const editingLineId: LineId | undefined =
    selection?.kind === "line" && !missing
      ? (activeLine?.id ?? "draft")
      : undefined
  const addedCheckpoint =
    isDefined(lastCheckpoint) &&
    !activeLine?.achievementIds.includes(lastCheckpoint)
      ? lastCheckpoint
      : undefined

  const model = useAchievementGraphModel(graph, {
    editingLineId,
    linePreview,
    coverRevisions: covers.revisions,
    lineCoverRevisions: lineCovers.revisions,
  })

  const { achievements, graphLines } = model

  const views = useMemo(
    () => achievementViews(achievements, graphLines),
    [achievements, graphLines],
  )

  const focusedLine = graphLines.find((line) => line.id === lineId)

  const showLinePreview = previewingLine && isDefined(editingLineId)

  const changeView = (next: AchievementView, line: LineId | null = null) => {
    setView(next)
    setLineId(line)
  }

  const selectView = (change: SelectionChange, same: boolean) => {
    const { selection: next } = change
    setPreviewingLine(false)

    if (!same) {
      setLinePreview(null)
    }

    if (linePreview && next?.kind === "achievement" && isDefined(next.id)) {
      // Leaving a preview restores the saved checkpoint positions.
      setView(views.viewFor(next.id, change.view ?? view, graph.lines))
    } else if (change.view) {
      setView(change.view)
    }

    if (isDefined(change.lineId)) {
      setLineId(change.lineId)
    } else if (
      !same &&
      lineId === "draft" &&
      !(next?.kind === "line" && !isDefined(next.id))
    ) {
      setLineId(null)
    }
  }

  return {
    ...model,
    view,
    setView,
    lineId,
    changeView,
    selectView,
    showLinePreview,
    setPreviewingLine,
    views,
    focusedLine,
    activeAchievement,
    activeLine,
    mainLineId,
    editingLineId,
    addedCheckpoint,
    missing,
    setLinePreview,
    covers,
    lineCovers,
  }
}
