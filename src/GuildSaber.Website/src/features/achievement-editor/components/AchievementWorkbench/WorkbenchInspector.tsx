import { CircleAlert } from "lucide-react"
import { useCallback } from "react"
import { isDefined } from "remeda"
import { toast } from "sonner"
import type {
  AchievementLineDefinition,
  ContextId,
  Item,
  SaveAchievement,
} from "@/client"
import type { Workbench } from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbench"
import type { useAchievementGraphMutations } from "@/features/achievement-editor/hooks/useAchievementGraphMutations"
import type { InspectorDraft } from "@/features/achievement-editor/hooks/useInspectorDraft"
import type { AchievementDraft } from "@/features/achievement-editor/utils/achievementDraft"
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert"
import { Button } from "@/components/ui/button"
import { AchievementInspector } from "@/features/achievement-editor/components/AchievementInspector"
import { LineInspector } from "@/features/achievement-editor/components/LineInspector"
import { ProfileInspector } from "@/features/achievement-editor/components/ProfileInspector"

interface Props {
  workbench: Workbench
  contextId: ContextId
  mutations: ReturnType<typeof useAchievementGraphMutations>
}

export function WorkbenchInspector({ workbench, contextId, mutations }: Props) {
  const { graph, model, focus, selection, busy, inspector, pick, isDesktop } =
    workbench
  const {
    activeAchievement,
    activeLine,
    editingLineId,
    mainLineId,
    achievementChoices,
    covers,
    lineCovers,
  } = model
  const {
    section,
    onDraftChange,
    openingDraft,
    onSaved,
    onClose,
    onDiscard,
    onPick,
  } = inspector
  const id = selection?.id

  const saveAchievementDraft = useCallback(
    (state: InspectorDraft<AchievementDraft> | null) => {
      onDraftChange(state ? { kind: "achievement", id, section, state } : null)
    },
    [onDraftChange, section, id],
  )
  const saveLineDraft = useCallback(
    (state: InspectorDraft<AchievementLineDefinition> | null) => {
      onDraftChange(state ? { kind: "line", id, state } : null)
    },
    [onDraftChange, id],
  )
  const saveProfileDraft = useCallback(
    (state: InspectorDraft<Item[]> | null) =>
      onDraftChange(state ? { kind: "profile", state } : null),
    [onDraftChange],
  )

  const showSuccess = (message: string) =>
    toast.success(message, {
      position: isDesktop ? "top-center" : "bottom-center",
    })

  const saveAchievement = async (body: SaveAchievement) => {
    const saved = await mutations.saveAchievement.mutateAsync({
      id: activeAchievement?.id,
      body,
    })
    onSaved(saved.id)
    showSuccess(activeAchievement ? "Achievement saved" : "Achievement created")
  }

  const saveLine = async (body: AchievementLineDefinition) => {
    const saved = await mutations.saveLine.mutateAsync({
      id: activeLine?.id,
      body,
    })
    onSaved(saved.id)
    showSuccess(activeLine ? "Line saved" : "Line created")
  }

  const saveProfile = async (items: Item[]) => {
    await mutations.saveProfileItems.mutateAsync(items)
    onSaved()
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

    inspector.onDeleted()
    showSuccess(activeAchievement ? "Achievement deleted" : "Line deleted")
  }

  const toggleMainLine = async () => {
    if (!activeLine) {
      return
    }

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

  if (model.missing) {
    return (
      <div className="grid gap-3 p-4">
        <Alert role="status" variant="destructive">
          <CircleAlert />
          <AlertTitle className="line-clamp-none">
            Selected item unavailable
          </AlertTitle>
          <AlertDescription>
            This item has been removed from the context.
            {workbench.dirty && " Edits to this item could not be saved."}
          </AlertDescription>
        </Alert>
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={busy}
          className="max-lg:h-10"
          onClick={inspector.onDeleted}
        >
          Close inspector
        </Button>
      </div>
    )
  }

  const controls = { busy, onClose, onDiscard }

  if (selection?.kind === "profile") {
    return (
      <ProfileInspector
        {...controls}
        profile={graph.profile}
        lines={graph.lines}
        achievements={achievementChoices}
        initialDraft={
          openingDraft?.kind === "profile" ? openingDraft.state : undefined
        }
        onDraftChange={saveProfileDraft}
        onSave={saveProfile}
      />
    )
  }

  if (selection?.kind === "achievement") {
    return (
      <AchievementInspector
        {...controls}
        key={id ?? "new-achievement"}
        achievement={activeAchievement}
        coverRevision={
          activeAchievement && covers.revisions[activeAchievement.id]
        }
        choices={achievementChoices.filter((choice) => choice.id !== id)}
        categories={model.categoryChoices}
        section={section}
        setSection={inspector.setSection}
        pick={pick}
        onPick={onPick}
        initialDraft={
          openingDraft?.kind === "achievement" && openingDraft.id === id
            ? openingDraft.state
            : undefined
        }
        onDraftChange={saveAchievementDraft}
        onSave={saveAchievement}
        onCoverUploaded={covers.onUpload}
        onDelete={activeAchievement ? deleteSelected : undefined}
      />
    )
  }

  if (!isDefined(editingLineId)) {
    return null
  }

  return (
    <LineInspector
      {...controls}
      ref={focus.lineInspector}
      key={id ?? "new-line"}
      line={activeLine}
      contextId={contextId}
      choices={achievementChoices}
      checkpointSectionRef={focus.checkpointSection}
      isMain={activeLine?.id === mainLineId}
      pick={pick}
      onPick={onPick}
      onPreview={model.setLinePreview}
      onViewLine={() => {
        workbench.changeView("lines", editingLineId)
        workbench.viewLine(editingLineId)
      }}
      initialDraft={
        openingDraft?.kind === "line" && openingDraft.id === id
          ? openingDraft.state
          : undefined
      }
      onDraftChange={saveLineDraft}
      onSave={saveLine}
      coverRevision={activeLine && lineCovers.revisions[activeLine.id]}
      onCoverUploaded={lineCovers.onUpload}
      onDelete={activeLine ? deleteSelected : undefined}
      onToggleMain={activeLine ? toggleMainLine : undefined}
      onSelectAchievement={(achievementId) =>
        workbench.select({
          selection: { kind: "achievement", id: achievementId },
          catalog: "achievement",
          view: model.views.viewFor(achievementId, workbench.view),
        })
      }
    />
  )
}
