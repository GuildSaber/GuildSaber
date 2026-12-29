import { isDefined } from "remeda"
import type { Workbench } from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbench"
import type { LineId } from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbenchModel"
import { AchievementLines } from "@/features/achievement-editor/components/AchievementWorkbench/AchievementLines"
import { StandaloneAchievements } from "@/features/achievement-editor/components/AchievementWorkbench/StandaloneAchievements"
import { GraphCanvas } from "@/features/achievement-editor/components/GraphCanvas"

export function WorkspaceView({ workbench }: { workbench: Workbench }) {
  const { busy, graph, model, focus, view, select, start, pick, inspector } =
    workbench
  const { activeAchievement, focusedLine, editingLineId, graphLines, views } =
    model
  const selectedId = activeAchievement?.id

  const editingPrerequisites =
    workbench.selection?.kind === "achievement" &&
    !model.missing &&
    workbench.showInspector &&
    inspector.section === "prerequisites"

  const openAchievement = (id: number, originLineId?: LineId) =>
    select({
      selection: { kind: "achievement", id, originLineId },
      catalog: "achievement",
      lineId: null,
    })

  const editLine = (id: LineId, target?: "checkpoints") =>
    select({
      selection: { kind: "line", id: id === "draft" ? undefined : id },
      catalog: "line",
      lineId: id,
      focusCheckpoints: target === "checkpoints",
    })

  const addToLine = (achievementId: number, id?: number) => {
    if (editingLineId === (id ?? "draft") && focus.lineInspector.current) {
      focus.lineInspector.current.addCheckpoint(achievementId)
      workbench.changeView("lines", editingLineId)
      inspector.returnToLine(achievementId)

      return
    }

    select({
      selection: { kind: "line", id },
      catalog: "line",
      lineId: id ?? "draft",
      view: "lines",
      focusCheckpoints: isDefined(id),
      appendCheckpoint: achievementId,
    })
  }

  if (workbench.showGraph) {
    return (
      <GraphCanvas
        ref={focus.graphCanvas}
        achievements={
          pick || focusedLine ? model.achievements : views.prerequisites
        }
        layoutLines={pick?.kind === "checkpoint" ? graph.lines : graphLines}
        selectedAchievementId={selectedId ?? null}
        focusedLine={focusedLine}
        editingLineId={editingLineId}
        onSelectAchievement={workbench.selectFromGraph}
        onSelectPrerequisites={
          editingPrerequisites
            ? undefined
            : (id) =>
                select({
                  selection: { kind: "achievement", id },
                  catalog: "achievement",
                  section: "prerequisites",
                })
        }
        onFocusLine={workbench.focusLine}
        onEditLine={editLine}
        onNavigateLineStart={workbench.viewLine}
        onNavigateCheckpoint={(id) =>
          select({
            selection: { kind: "achievement", id, browseOnly: true },
            catalog: "achievement",
            stayOnControls: true,
          })
        }
        pickingAchievement={pick?.kind}
        pickedAchievementIds={pick?.ids}
        onFinishPicking={workbench.finishPicking}
        className="h-full"
      />
    )
  }

  if (view === "lines") {
    return (
      <AchievementLines
        lines={graphLines}
        byId={views.byId}
        addedId={model.addedCheckpoint}
        mainLineId={model.mainLineId}
        editingLineId={editingLineId}
        selectedId={selectedId}
        busy={busy}
        onEdit={openAchievement}
        onEditLine={editLine}
        onViewGraph={(line) => workbench.changeView("prerequisites", line.id)}
        onCreate={() => start("line")}
      />
    )
  }

  return (
    <StandaloneAchievements
      achievements={views.standalone}
      lines={graphLines}
      selectedId={selectedId}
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
        workbench.creating === "achievement"
          ? undefined
          : () => start("achievement")
      }
    />
  )
}
