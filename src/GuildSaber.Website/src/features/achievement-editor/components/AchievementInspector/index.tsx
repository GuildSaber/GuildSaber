import type { AchievementEdit, SaveAchievement } from "@/client"
import { Button } from "@/components/ui/button"
import { Checkbox } from "@/components/ui/checkbox"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import {
  ACHIEVEMENT_NAME_MAX_LENGTH,
  achievementDraft,
  buildAchievementRequest,
  opaqueColor,
  type AchievementDraft,
  type GroupDraft,
} from "@/features/achievement-editor/achievementDraft"
import { AchievementCover } from "@/features/achievement-editor/components/AchievementCover"
import { PrerequisiteGroups } from "@/features/achievement-editor/components/AchievementInspector/PrerequisiteGroups"
import {
  CategoryBalance,
  RequirementFields,
} from "@/features/achievement-editor/components/AchievementInspector/RequirementFields"
import {
  InspectorActions,
  InspectorFeedback,
  InspectorField,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import {
  useInspectorDraft,
  type AchievementSection,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import { colorHex } from "@/features/achievement-editor/utils"
import { EyeOff, GitBranch, Medal, Settings2, X } from "lucide-react"
import { useId, useMemo, useRef, useState, type SubmitEvent } from "react"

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
  initialDraft?: InspectorDraft<AchievementDraft>
  onDraftChange: (draft: InspectorDraft<AchievementDraft> | null) => void
  onSave: (body: SaveAchievement) => Promise<AchievementEdit>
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
  initialDraft,
  onDraftChange,
  onSave,
  onDelete,
  coverRevision,
  onCoverUploaded,
}: Props) => {
  const incoming = useMemo(() => achievementDraft(achievement), [achievement])
  const { draft, baseline, dirty, changedRemotely, setDraft, resetDraft } = useInspectorDraft(incoming, {
    initialDraft,
    picking: Boolean(pick),
    onDraftChange,
  })
  const [error, setError] = useState<string | null>(null)
  const nextGroup = useRef(0)
  const inputId = useId()
  const creating = !achievement
  const updateDraft = (value: Partial<AchievementDraft>) => {
    setDraft((previous) => ({ ...previous, ...value }))
    setError(null)
    onPick(null)
  }

  const updateGroups = (update: (groups: GroupDraft[]) => GroupDraft[]) => {
    setDraft((previous) => ({ ...previous, groups: update(previous.groups) }))
    setError(null)
  }

  const addGroup = () => {
    while (draft.groups.some((group) => group.key === `new-${nextGroup.current}`)) {
      nextGroup.current += 1
    }

    const key = `new-${nextGroup.current}`
    nextGroup.current += 1
    onPick(null)
    updateGroups((groups) => [...groups, { key, count: "1", ids: [] }])
  }

  const submit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    if (busy || (!dirty && !creating)) {
      return
    }

    const request = buildAchievementRequest(draft, baseline.name)

    if ("error" in request) {
      setSection(request.section)
      setError(request.error)

      return
    }

    setError(null)

    try {
      resetDraft(achievementDraft(await onSave(request.body)))
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : "The achievement could not be saved.")
    }
  }

  const remove = async () => {
    setError(null)

    try {
      await onDelete?.()
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : "The achievement could not be deleted.")
    }
  }

  return (
    <form onSubmit={submit} noValidate className="flex min-h-0 flex-1 flex-col">
      <header className="flex items-center gap-3 border-b px-4 py-2 lg:py-4">
        <div
          className="flex size-9 shrink-0 items-center justify-center rounded-lg border"
          style={{ color: colorHex(draft.color) }}
        >
          <Medal className="size-5" />
        </div>
        <div className="min-w-0 flex-1">
          <p className="text-muted-foreground text-xs">{creating ? "Achievement" : `Achievement #${achievement.id}`}</p>
          <h2 className="truncate text-sm font-semibold" title={draft.name}>
            {draft.name.trim() || "New achievement"}
          </h2>
        </div>
        {dirty && <span className="text-xs text-amber-600 dark:text-amber-400">Unsaved</span>}
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          aria-label="Close inspector"
          disabled={busy}
          onClick={onClose}
        >
          <X className="size-4" />
        </Button>
      </header>
      <div
        className="grid grid-cols-[minmax(0,1fr)_minmax(0,1.35fr)] border-b p-1.5"
        role="group"
        aria-label="Achievement sections"
      >
        <Button
          type="button"
          size="sm"
          variant={section === "details" ? "secondary" : "ghost"}
          className="min-w-0 gap-1.5 px-1 text-xs"
          aria-pressed={section === "details"}
          onClick={() => setSection("details")}
        >
          <Settings2 className="size-3.5" /> Details
        </Button>
        <Button
          type="button"
          size="sm"
          variant={section === "prerequisites" ? "secondary" : "ghost"}
          className="min-w-0 gap-1.5 px-1 text-xs"
          aria-pressed={section === "prerequisites"}
          onClick={() => setSection("prerequisites")}
        >
          <GitBranch className="size-3.5" />
          Prerequisites
          {draft.groups.length > 0 && (
            <span className="text-muted-foreground font-mono text-[10px]">{draft.groups.length}</span>
          )}
        </Button>
      </div>
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        {section === "details" ? (
          <fieldset disabled={busy} className="space-y-4 p-4">
            <div className="grid grid-cols-[minmax(0,1fr)_auto] items-end gap-2">
              <InspectorField label="Name">
                {(field) => (
                  <Input
                    {...field}
                    required
                    maxLength={ACHIEVEMENT_NAME_MAX_LENGTH}
                    value={draft.name}
                    onChange={(event) => updateDraft({ name: event.target.value })}
                  />
                )}
              </InspectorField>
              <InspectorField label="Color">
                {(field) => (
                  <Input
                    {...field}
                    type="color"
                    className="w-12 px-1 py-1"
                    value={colorHex(draft.color)}
                    onChange={(event) => updateDraft({ color: opaqueColor(event.target.value) })}
                  />
                )}
              </InspectorField>
            </div>
            <div className="bg-muted/45 grid gap-3 rounded-lg border p-3">
              <RequirementFields
                draft={draft.requirement}
                creating={creating}
                categories={categories}
                onChange={(requirement) => updateDraft({ requirement })}
              />
              {draft.requirement.type === "Milestone" && (
                <p className="text-muted-foreground text-xs leading-relaxed">
                  Players earn this achievement once they meet every prerequisite group.
                  {draft.groups.length === 0 && " With no groups, members earn it automatically."}
                </p>
              )}
            </div>
            <div className="grid gap-2">
              <div className="flex items-start gap-2.5">
                <Checkbox
                  id={`${inputId}-hidden`}
                  checked={draft.hidden}
                  onCheckedChange={(hidden) => updateDraft({ hidden: hidden === true })}
                />
                <Label htmlFor={`${inputId}-hidden`} className="gap-1.5 text-xs">
                  <EyeOff className="text-muted-foreground size-3.5" /> Hide until earned
                </Label>
              </div>
              <InspectorField label="Completion XP" hint="Optional XP awarded while the achievement is earned.">
                {(field) => (
                  <Input
                    {...field}
                    inputMode="decimal"
                    placeholder="No reward"
                    value={draft.reward}
                    onChange={(event) => updateDraft({ reward: event.target.value })}
                  />
                )}
              </InspectorField>
              {draft.reward !== "" && (
                <CategoryBalance
                  categories={categories}
                  label="Also credit to"
                  emptyLabel="Context balance only"
                  value={draft.rewardCategoryId}
                  onChange={(rewardCategoryId) => updateDraft({ rewardCategoryId })}
                />
              )}
              <InspectorField label="Discord role ID" hint="Optional role awarded on completion.">
                {(field) => (
                  <Input
                    {...field}
                    inputMode="numeric"
                    placeholder="Discord snowflake"
                    value={draft.role}
                    onChange={(event) => updateDraft({ role: event.target.value.trim() })}
                  />
                )}
              </InspectorField>
            </div>
            {achievement && (
              <AchievementCover
                kind="achievement"
                contextId={achievement.contextId}
                id={achievement.id}
                coverRevision={coverRevision}
                onUploaded={onCoverUploaded}
              />
            )}
          </fieldset>
        ) : (
          <PrerequisiteGroups
            groups={draft.groups}
            choices={choices}
            busy={busy}
            pick={pick}
            onPick={onPick}
            onChange={updateGroups}
            onAdd={addGroup}
          />
        )}
      </div>
      {changedRemotely && !busy && (
        <p role="status" className="px-3 pb-2 text-xs text-amber-600 dark:text-amber-400">
          The saved definition changed while you were editing. Reset to load the latest version. Saving replaces it.
        </p>
      )}
      {error && (
        <div className="max-h-36 overflow-y-auto px-3 pb-2">
          <InspectorFeedback error={error} />
        </div>
      )}
      <InspectorActions
        deleteName="achievement"
        creating={creating}
        dirty={dirty}
        busy={busy}
        onDelete={onDelete ? () => void remove() : undefined}
        onReset={() => {
          resetDraft()
          setError(null)
          onPick(null)
        }}
      />
    </form>
  )
}
