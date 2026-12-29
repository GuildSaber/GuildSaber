import { useIsMutating } from "@tanstack/react-query"
import { CircleAlert, Library } from "lucide-react"
import { useLayoutEffect } from "react"
import type { ContextId, PlayerId } from "@/client"
import type { EditorDraft } from "@/features/achievement-editor/hooks/useInspectorDraft"
import type { AchievementGraphConfiguration } from "@/features/achievement-editor/queries/graph"
import { SidebarPortal } from "@/components/SideBar"
import { Alert, AlertDescription } from "@/components/ui/alert"
import { Button } from "@/components/ui/button"
import { Card } from "@/components/ui/card"
import {
  DiscardEditorChangesDialog,
  type EditorNavigationBlocker,
} from "@/features/achievement-editor/components/AchievementWorkbench/DiscardEditorChangesDialog"
import { EditorHeader } from "@/features/achievement-editor/components/AchievementWorkbench/EditorHeader"
import { GraphCatalog } from "@/features/achievement-editor/components/AchievementWorkbench/GraphCatalog"
import { useWorkbench } from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbench"
import { WorkbenchInspector } from "@/features/achievement-editor/components/AchievementWorkbench/WorkbenchInspector"
import { WorkspaceView } from "@/features/achievement-editor/components/AchievementWorkbench/WorkspaceView"
import { useAchievementGraphMutations } from "@/features/achievement-editor/hooks/useAchievementGraphMutations"
import { cn } from "@/lib/utils"

interface Props {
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
}

export function AchievementWorkbench({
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
}: Props) {
  const mutations = useAchievementGraphMutations(contextId, playerId, accessKey)
  const uploads = useIsMutating({
    mutationKey: ["achievement-cover", contextId],
  })

  const busy =
    uploads > 0 ||
    Object.values(mutations).some((mutation) => mutation.isPending)

  const workbench = useWorkbench({ graph, draft, busy, onDraftChange })

  const { model, focus, view, inspecting, showInspector, showLinePreview } =
    workbench
  const createKind = view === "lines" ? "line" : "achievement"

  useLayoutEffect(() => onBusyChange(busy), [busy, onBusyChange])

  return (
    <>
      <EditorHeader
        view={view}
        lineCount={model.graphLines.length}
        standaloneCount={model.views.standalone.length}
        busy={busy}
        picking={Boolean(workbench.pick)}
        hideOnMobile={showInspector && !showLinePreview}
        onChange={workbench.changeView}
        onReturnToLine={
          showLinePreview ? () => workbench.inspector.returnToLine() : undefined
        }
        onCreate={
          workbench.creating === createKind
            ? undefined
            : () => workbench.start(createKind)
        }
      />

      {refreshError && (
        <Alert
          variant="destructive"
          role="status"
          className="items-center border-destructive/30 py-2"
        >
          <CircleAlert />
          <AlertDescription className="flex flex-wrap items-center gap-2">
            <span>
              Could not refresh the configuration. The editor may be out of
              date.
            </span>
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="ml-auto max-lg:h-10"
              onClick={onRetry}
            >
              Retry
            </Button>
          </AlertDescription>
        </Alert>
      )}

      <SidebarPortal title="Achievement catalog" icon={Library}>
        <GraphCatalog workbench={workbench} />
      </SidebarPortal>
      <div
        data-inspecting={inspecting || undefined}
        className={cn(
          "grid min-h-0 min-w-0 flex-1 grid-cols-1 gap-3",
          showInspector &&
            "lg:grid-cols-[minmax(0,1fr)_18.75rem] xl:grid-cols-[minmax(0,1fr)_21rem]",
        )}
      >
        <Card
          ref={focus.viewport}
          role="region"
          tabIndex={-1}
          aria-label="Achievement workspace"
          className={cn(
            "min-h-0 min-w-0 overflow-hidden border py-0",
            inspecting && "max-lg:hidden",
          )}
        >
          <WorkspaceView workbench={workbench} />
        </Card>

        {showInspector && (
          <Card
            ref={focus.inspector}
            tabIndex={-1}
            role="complementary"
            aria-label="Editor inspector"
            className={cn(
              "min-h-0 min-w-0 gap-0 overflow-clip border py-0",
              !inspecting && "max-lg:hidden",
            )}
          >
            <WorkbenchInspector
              workbench={workbench}
              contextId={contextId}
              mutations={mutations}
            />
          </Card>
        )}
      </div>

      <DiscardEditorChangesDialog
        busy={busy}
        dirty={workbench.dirty}
        blocker={blocker}
        {...workbench.confirmation}
      />
    </>
  )
}
