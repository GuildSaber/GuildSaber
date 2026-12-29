import { EyeOff, MapPinOff, type LucideIcon } from "lucide-react"
import { useId } from "react"
import type { AchievementEdit } from "@/client"
import type { Choice } from "@/features/achievement-editor/components/InspectorControls"
import { Checkbox } from "@/components/ui/checkbox"
import {
  Field,
  FieldContent,
  FieldDescription,
  FieldLabel,
  FieldGroup,
  FieldSet,
} from "@/components/ui/field"
import { Separator } from "@/components/ui/separator"
import { AchievementCover } from "@/features/achievement-editor/components/AchievementCover"
import {
  CategoryBalance,
  RequirementFields,
} from "@/features/achievement-editor/components/AchievementInspector/RequirementFields"
import { InspectorInput } from "@/features/achievement-editor/components/InspectorFields"
import { colorHex } from "@/features/achievement-editor/utils/achievementDisplay"
import {
  ACHIEVEMENT_NAME_MAX_LENGTH,
  changeRequirement,
  hasPassRequirement,
  opaqueColor,
  type AchievementDraft,
} from "@/features/achievement-editor/utils/achievementDraft"
import { RequirementType } from "@/features/achievement-editor/utils/achievementTypes"

interface Props {
  achievement?: AchievementEdit
  draft: AchievementDraft
  categories: Choice[]
  busy: boolean
  showMapVisibility: boolean
  onChange: (value: Partial<AchievementDraft>) => void
  coverRevision?: number
  onCoverUploaded: (id: number, revision: number) => void
}

export function AchievementDetails({
  achievement,
  draft,
  categories,
  busy,
  showMapVisibility,
  onChange,
  coverRevision,
  onCoverUploaded,
}: Props) {
  const creating = !achievement

  const canHideOnMaps =
    hasPassRequirement(draft.requirement.type) || showMapVisibility

  return (
    <FieldSet disabled={busy} className="min-w-0 gap-4 p-4 max-lg:pr-8">
      <FieldGroup className="grid grid-cols-[minmax(0,1fr)_3.5rem] items-end gap-3">
        <InspectorInput
          label="Name"
          required
          data-new-name={creating || undefined}
          maxLength={ACHIEVEMENT_NAME_MAX_LENGTH}
          value={draft.name}
          onChange={(name) => onChange({ name })}
        />
        <InspectorInput
          label="Color"
          type="color"
          className="cursor-pointer p-1"
          value={colorHex(draft.color)}
          onChange={(color) => onChange({ color: opaqueColor(color) })}
        />
      </FieldGroup>
      <Separator />
      <FieldGroup className="gap-3">
        <RequirementFields
          draft={draft.requirement}
          creating={creating}
          categories={categories}
          onChange={(requirement) =>
            onChange(changeRequirement(draft, requirement))
          }
        />
        {draft.requirement.type === RequirementType.Milestone && (
          <FieldDescription className="text-xs">
            {draft.groups.length === 0
              ? "Everyone earns this milestone automatically. Add prerequisites to limit it."
              : "Earned when all prerequisite groups are complete."}
          </FieldDescription>
        )}
      </FieldGroup>
      <Separator />
      <FieldGroup className="gap-2">
        <VisibilityOption
          label="Hide until earned"
          icon={EyeOff}
          checked={draft.hidden}
          onChange={(hidden) => onChange({ hidden })}
        />
        {canHideOnMaps && (
          <VisibilityOption
            label="Hide on ranked maps"
            icon={MapPinOff}
            hint="This only affects map listings. Progress and rewards stay the same."
            checked={draft.excludeFromRankedMaps}
            onChange={(excludeFromRankedMaps) =>
              onChange({ excludeFromRankedMaps })
            }
          />
        )}
      </FieldGroup>
      <Separator />
      <FieldGroup className="gap-3">
        <h3 className="text-sm font-semibold">Rewards</h3>
        <InspectorInput
          label="Completion XP"
          inputMode="decimal"
          placeholder="None"
          value={draft.reward}
          onChange={(reward) => onChange({ reward })}
        />
        {draft.reward !== "" && (
          <CategoryBalance
            categories={categories}
            label="Also credit to"
            emptyLabel="Context balance only"
            value={draft.rewardCategoryId}
            onChange={(rewardCategoryId) => onChange({ rewardCategoryId })}
          />
        )}
        <InspectorInput
          label="Discord role ID on completion"
          inputMode="numeric"
          placeholder="None"
          value={draft.role}
          onChange={(role) => onChange({ role: role.trim() })}
        />
      </FieldGroup>
      {achievement && (
        <AchievementCover
          kind="achievement"
          contextId={achievement.contextId}
          id={achievement.id}
          coverRevision={coverRevision}
          onUploaded={onCoverUploaded}
        />
      )}
    </FieldSet>
  )
}

function VisibilityOption({
  icon: Icon,
  label,
  hint,
  checked,
  onChange,
}: {
  icon: LucideIcon
  label: string
  hint?: string
  checked: boolean
  onChange: (checked: boolean) => void
}) {
  const id = useId()

  const description = hint ? `${id}-hint` : undefined

  return (
    <Field orientation="horizontal" className="gap-2">
      <Checkbox
        id={id}
        aria-describedby={description}
        className="mt-1! max-lg:mt-2.5! max-lg:size-5"
        checked={checked}
        onCheckedChange={(value) => onChange(value === true)}
      />
      <FieldContent className="gap-0.5">
        <FieldLabel
          htmlFor={id}
          className="min-h-6 w-full cursor-pointer gap-1.5 text-sm max-lg:min-h-10"
        >
          <Icon className="size-3.5 shrink-0 text-muted-foreground" />
          {label}
        </FieldLabel>
        {hint && (
          <FieldDescription id={description} className="text-xs">
            {hint}
          </FieldDescription>
        )}
      </FieldContent>
    </Field>
  )
}
