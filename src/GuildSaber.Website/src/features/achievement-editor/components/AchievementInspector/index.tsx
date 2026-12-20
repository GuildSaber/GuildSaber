import { EyeOff, GitBranch, MapPinOff, Medal, Settings2 } from "lucide-react"
import { useId, useMemo, useRef, useState, type SubmitEvent } from "react"
import type { AchievementEdit, SaveAchievement } from "@/client"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import { Checkbox } from "@/components/ui/checkbox"
import {
  Field,
  FieldContent,
  FieldDescription,
  FieldLabel,
} from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { AchievementCover } from "@/features/achievement-editor/components/AchievementCover"
import { PrerequisiteGroups } from "@/features/achievement-editor/components/AchievementInspector/PrerequisiteGroups"
import {
  CategoryBalance,
  RequirementFields,
} from "@/features/achievement-editor/components/AchievementInspector/RequirementFields"
import {
  InspectorActions,
  InspectorHeader,
  InspectorField,
  type Choice,
  type GraphPick,
} from "@/features/achievement-editor/components/InspectorControls"
import {
  useInspectorDraft,
  type AchievementSection,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import { colorHex } from "@/features/achievement-editor/utils/achievementDisplay"
import {
  ACHIEVEMENT_NAME_MAX_LENGTH,
  achievementDraft,
  buildAchievementRequest,
  changeRequirement,
  hasPassRequirement,
  opaqueColor,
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
  const { draft, baseline, dirty, changedRemotely, setDraft } =
    useInspectorDraft(incoming, {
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
    while (
      draft.groups.some((group) => group.key === `new-${nextGroup.current}`)
    ) {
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
      await onSave(request.body)
    } catch (requestError) {
      setError(
        requestError instanceof Error
          ? requestError.message
          : "The achievement could not be saved.",
      )
    }
  }

  const remove = async () => {
    setError(null)

    try {
      await onDelete?.()
    } catch (requestError) {
      setError(
        requestError instanceof Error
          ? requestError.message
          : "The achievement could not be deleted.",
      )
    }
  }

  return (
    <form onSubmit={submit} noValidate className="flex min-h-0 flex-1 flex-col">
      <InspectorHeader
        title={draft.name.trim() || "New achievement"}
        icon={
          <Medal className="size-5" style={{ color: colorHex(draft.color) }} />
        }
        id={achievement?.id}
        dirty={dirty}
        busy={busy}
        onClose={onClose}
      />
      <ButtonGroup
        className="grid w-full grid-cols-[minmax(0,1fr)_minmax(0,1.35fr)] border-b p-1.5"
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
            <span className="font-mono text-[10px] text-muted-foreground">
              {draft.groups.length}
            </span>
          )}
        </Button>
      </ButtonGroup>
      <div className="relative flex-1 lg:min-h-0 lg:overflow-y-auto">
        {section === "details" ? (
          <fieldset disabled={busy} className="min-w-0 space-y-3 p-4">
            <div className="grid grid-cols-[minmax(0,1fr)_auto] items-end gap-2">
              <InspectorField label="Name">
                {(field) => (
                  <Input
                    {...field}
                    required
                    data-new-name={creating || undefined}
                    maxLength={ACHIEVEMENT_NAME_MAX_LENGTH}
                    value={draft.name}
                    onChange={(event) =>
                      updateDraft({ name: event.target.value })
                    }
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
                    onChange={(event) =>
                      updateDraft({ color: opaqueColor(event.target.value) })
                    }
                  />
                )}
              </InspectorField>
            </div>
            <div className="grid gap-2.5 border-t pt-3">
              <RequirementFields
                draft={draft.requirement}
                creating={creating}
                categories={categories}
                onChange={(requirement) =>
                  updateDraft(changeRequirement(draft, requirement))
                }
              />
              {draft.requirement.type === "Milestone" && (
                <p className="text-xs leading-relaxed text-muted-foreground">
                  {draft.groups.length === 0
                    ? "Everyone earns this milestone automatically. Add prerequisites to limit it."
                    : "Earned when all prerequisite groups are complete."}
                </p>
              )}
            </div>
            <div className="grid gap-1 border-t pt-2">
              <Field orientation="horizontal" className="gap-2">
                <Checkbox
                  id={`${inputId}-hidden`}
                  className="max-lg:size-5"
                  checked={draft.hidden}
                  onCheckedChange={(hidden) =>
                    updateDraft({ hidden: hidden === true })
                  }
                />
                <FieldLabel
                  htmlFor={`${inputId}-hidden`}
                  className="min-h-6 w-full cursor-pointer gap-1.5 text-sm max-lg:min-h-9"
                >
                  <EyeOff className="size-3.5 text-muted-foreground" /> Hide
                  until earned
                </FieldLabel>
              </Field>
              {(hasPassRequirement(draft.requirement.type) ||
                baseline.excludeFromRankedMaps) && (
                <Field orientation="horizontal" className="items-start gap-2">
                  <Checkbox
                    id={`${inputId}-ranked-maps`}
                    className="mt-1! max-lg:mt-2! max-lg:size-5"
                    aria-describedby={`${inputId}-ranked-maps-hint`}
                    checked={draft.excludeFromRankedMaps}
                    onCheckedChange={(checked) =>
                      updateDraft({ excludeFromRankedMaps: checked === true })
                    }
                  />
                  <FieldContent className="gap-0.5">
                    <FieldLabel
                      htmlFor={`${inputId}-ranked-maps`}
                      className="min-h-6 w-full cursor-pointer gap-1.5 text-sm max-lg:min-h-9"
                    >
                      <MapPinOff className="size-3.5 shrink-0 text-muted-foreground" />{" "}
                      Hide on ranked maps
                    </FieldLabel>
                    <FieldDescription
                      id={`${inputId}-ranked-maps-hint`}
                      className="text-xs leading-relaxed"
                    >
                      This only affects map listings. Progress and rewards stay
                      the same.
                    </FieldDescription>
                  </FieldContent>
                </Field>
              )}
            </div>
            <div className="grid gap-2.5 border-t pt-3">
              <h3 className="text-sm font-semibold">Rewards</h3>
              <InspectorField label="Completion XP">
                {(field) => (
                  <Input
                    {...field}
                    inputMode="decimal"
                    placeholder="None"
                    value={draft.reward}
                    onChange={(event) =>
                      updateDraft({ reward: event.target.value })
                    }
                  />
                )}
              </InspectorField>
              {draft.reward !== "" && (
                <CategoryBalance
                  categories={categories}
                  label="Also credit to"
                  emptyLabel="Context balance only"
                  value={draft.rewardCategoryId}
                  onChange={(rewardCategoryId) =>
                    updateDraft({ rewardCategoryId })
                  }
                />
              )}
              <InspectorField label="Discord role ID on completion">
                {(field) => (
                  <Input
                    {...field}
                    inputMode="numeric"
                    placeholder="None"
                    value={draft.role}
                    onChange={(event) =>
                      updateDraft({ role: event.target.value.trim() })
                    }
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
      <InspectorActions
        error={error}
        warning={
          changedRemotely
            ? "The saved definition changed while you were editing. Saving will overwrite those changes."
            : undefined
        }
        deleteName="achievement"
        creating={creating}
        dirty={dirty}
        busy={busy}
        onDelete={onDelete ? () => void remove() : undefined}
        onDiscard={onDiscard}
      />
    </form>
  )
}
