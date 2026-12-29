import { GitBranch, Medal, Settings2 } from "lucide-react"
import { useMemo } from "react"
import type { AchievementEdit, SaveAchievement } from "@/client"
import type {
  Choice,
  GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import { Badge } from "@/components/ui/badge"
import { Tabs, TabsList, TabsTrigger, TabsContent } from "@/components/ui/tabs"
import { AchievementDetails } from "@/features/achievement-editor/components/AchievementInspector/AchievementDetails"
import { PrerequisiteGroups } from "@/features/achievement-editor/components/AchievementInspector/PrerequisiteGroups"
import { InspectorForm } from "@/features/achievement-editor/components/InspectorForm"
import {
  useInspectorDraft,
  type AchievementSection,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import { colorHex } from "@/features/achievement-editor/utils/achievementDisplay"
import {
  achievementDraft,
  buildAchievementRequest,
  type AchievementDraft,
  type GroupDraft,
} from "@/features/achievement-editor/utils/achievementDraft"

interface Props {
  achievement?: AchievementEdit
  choices: Choice[]
  categories: Choice[]
  section: AchievementSection
  setSection: (section: AchievementSection) => void
  busy: boolean
  pick: GraphPick | null
  onPick: (request: GraphPick | null) => void
  onClose: () => void
  onDiscard: () => void
  initialDraft?: InspectorDraft<AchievementDraft>
  onDraftChange: (draft: InspectorDraft<AchievementDraft> | null) => void
  onSave: (body: SaveAchievement) => Promise<void>
  coverRevision?: number
  onCoverUploaded: (id: number, revision: number) => void
  onDelete?: () => Promise<void>
}

export const AchievementInspector = ({
  achievement,
  choices,
  categories,
  section,
  setSection,
  busy,
  pick,
  onPick,
  onClose,
  onDiscard,
  initialDraft,
  onDraftChange,
  onSave,
  onDelete,
  coverRevision,
  onCoverUploaded,
}: Props) => {
  const incoming = useMemo(() => achievementDraft(achievement), [achievement])
  const {
    draft,
    baseline,
    dirty,
    changedRemotely,
    setDraft,
    error,
    setError,
    run,
  } = useInspectorDraft(incoming, {
    initialDraft,
    picking: Boolean(pick),
    onDraftChange,
  })

  const creating = !achievement

  const updateDraft = (value: Partial<AchievementDraft>) => {
    setDraft((previous) => ({ ...previous, ...value }))
    onPick(null)
  }

  const updateGroups = (update: (groups: GroupDraft[]) => GroupDraft[]) => {
    setDraft((previous) => ({ ...previous, groups: update(previous.groups) }))
  }

  const addGroup = () => {
    const key = crypto.randomUUID()
    onPick(null)
    updateGroups((groups) => [...groups, { key, count: "1", ids: [] }])
  }

  const save = () => {
    const request = buildAchievementRequest(draft, baseline.name)

    if ("error" in request) {
      setSection(request.section)
      setError(request.error)

      return
    }

    void run(() => onSave(request.body), "The achievement could not be saved.")
  }

  return (
    <InspectorForm
      title={draft.name.trim() || "New achievement"}
      icon={
        <Medal className="size-5" style={{ color: colorHex(draft.color) }} />
      }
      id={achievement?.id}
      creating={creating}
      dirty={dirty}
      busy={busy}
      error={error}
      warning={
        changedRemotely
          ? "The saved definition changed while you were editing. Saving will overwrite those changes."
          : undefined
      }
      deleteName="achievement"
      onDelete={
        onDelete
          ? () => void run(onDelete, "The achievement could not be deleted.")
          : undefined
      }
      onSave={save}
      onClose={onClose}
      onDiscard={onDiscard}
    >
      <Tabs
        value={section}
        onValueChange={(value) => {
          if (value === "details" || value === "prerequisites") {
            setSection(value)
          }
        }}
        className="min-h-0 flex-1 gap-0"
      >
        <div className="px-3 pt-3">
          <TabsList
            className="grid w-full grid-cols-[1fr_1.5fr] max-lg:h-12!"
            aria-label="Achievement sections"
          >
            <TabsTrigger value="details" className="cursor-pointer text-xs">
              <Settings2 className="size-3.5" /> Details
            </TabsTrigger>
            <TabsTrigger
              value="prerequisites"
              className="cursor-pointer text-xs"
            >
              <GitBranch className="size-3.5" /> Prerequisites
              {draft.groups.length > 0 && (
                <Badge
                  variant="secondary"
                  className="px-1.5 py-0 text-xs tabular-nums"
                >
                  {draft.groups.length}
                </Badge>
              )}
            </TabsTrigger>
          </TabsList>
        </div>
        <TabsContent value="details" className="lg:min-h-0 lg:overflow-y-auto">
          <AchievementDetails
            achievement={achievement}
            draft={draft}
            categories={categories}
            busy={busy}
            onChange={updateDraft}
            showMapVisibility={baseline.excludeFromRankedMaps}
            coverRevision={coverRevision}
            onCoverUploaded={onCoverUploaded}
          />
        </TabsContent>
        <TabsContent
          value="prerequisites"
          className="lg:min-h-0 lg:overflow-y-auto"
        >
          <PrerequisiteGroups
            groups={draft.groups}
            choices={choices}
            busy={busy}
            pick={pick}
            onPick={onPick}
            onChange={updateGroups}
            onAdd={addGroup}
          />
        </TabsContent>
      </Tabs>
    </InspectorForm>
  )
}
