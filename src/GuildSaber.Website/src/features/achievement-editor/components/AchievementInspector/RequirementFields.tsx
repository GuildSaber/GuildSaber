import { LockKeyhole } from "lucide-react"
import { entries } from "remeda"
import { FieldDescription, FieldGroup } from "@/components/ui/field"
import {
  ChoicePicker,
  SelectedChoices,
  type Choice,
} from "@/features/achievement-editor/components/InspectorControls"
import {
  InspectorInput,
  InspectorSelect,
} from "@/features/achievement-editor/components/InspectorFields"
import {
  categoryFilterNames,
  requirementNames,
} from "@/features/achievement-editor/utils/achievementDisplay"
import {
  hasPassRequirement,
  type AchievementDraft,
} from "@/features/achievement-editor/utils/achievementDraft"
import {
  RequirementType,
  CategoryFilterType,
} from "@/features/achievement-editor/utils/achievementTypes"

type RequirementDraft = AchievementDraft["requirement"]

interface Props {
  draft: RequirementDraft
  creating: boolean
  categories: Choice[]
  onChange: (next: RequirementDraft) => void
}

export function RequirementFields({
  draft,
  creating,
  categories,
  onChange,
}: Props) {
  const isStarRange =
    draft.type === RequirementType.DiffStar ||
    draft.type === RequirementType.AccStar
  const hasPassCount = hasPassRequirement(draft.type)
  const hasCategoryList =
    draft.filter === CategoryFilterType.AnySelected ||
    draft.filter === CategoryFilterType.AllSelected

  const update = (partial: Partial<RequirementDraft>) =>
    onChange({ ...draft, ...partial })

  return (
    <>
      {creating ? (
        <InspectorSelect
          label="Requirement"
          hint="You can’t change the type after creation."
          value={draft.type}
          options={entries(requirementNames)}
          onChange={(type) => update({ type })}
        />
      ) : (
        <h3
          className="flex items-center gap-1.5 text-sm font-semibold"
          title="Requirement type is fixed after creation"
        >
          <span className="sr-only">Requirement</span>
          {requirementNames[draft.type]}
          <LockKeyhole
            className="size-3.5 text-muted-foreground"
            aria-label="Fixed after creation"
          />
        </h3>
      )}
      {draft.type === RequirementType.RankedMapList && (
        <FieldDescription className="text-xs">
          Choose eligible maps when ranking them.
        </FieldDescription>
      )}
      {hasPassCount && (
        <FieldGroup className="grid grid-cols-2 gap-3">
          <InspectorInput
            label="Required passes"
            type="number"
            min={0}
            max={0xffff_ffff}
            step={1}
            value={draft.count}
            onChange={(count) => update({ count })}
          />
          <InspectorInput
            label="XP per pass"
            inputMode="decimal"
            placeholder="None"
            value={draft.perPassXp}
            onChange={(perPassXp) => update({ perPassXp })}
          />
        </FieldGroup>
      )}
      {isStarRange && (
        <FieldGroup className="grid grid-cols-2 gap-3">
          <InspectorInput
            label="Min. stars"
            hint="Inclusive"
            inputMode="decimal"
            value={draft.minStar}
            onChange={(minStar) => update({ minStar })}
          />
          <InspectorInput
            label="Max. stars"
            hint="Exclusive"
            inputMode="decimal"
            placeholder="No limit"
            value={draft.maxStar}
            onChange={(maxStar) => update({ maxStar })}
          />
        </FieldGroup>
      )}
      {hasPassCount && (
        <>
          <InspectorSelect
            label="Map pool"
            value={draft.filter}
            options={entries(categoryFilterNames)}
            onChange={(filter) => update({ filter })}
          />
          {hasCategoryList && (
            <>
              <SelectedChoices
                choices={categories}
                ids={draft.categoryIds}
                onRemove={(id) =>
                  update({
                    categoryIds: draft.categoryIds.filter(
                      (candidate) => candidate !== id,
                    ),
                  })
                }
              />
              <ChoicePicker
                label="Add category"
                searchLabel="Find a map category"
                choices={categories.filter(
                  (category) => !draft.categoryIds.includes(category.id),
                )}
                onChoose={(id) =>
                  update({ categoryIds: [...draft.categoryIds, id] })
                }
              />
              {!categories.length && (
                <FieldDescription className="text-xs">
                  This context has no map categories.
                </FieldDescription>
              )}
            </>
          )}
        </>
      )}
      {draft.type === RequirementType.XpThreshold && (
        <>
          <InspectorInput
            label="Required XP"
            inputMode="decimal"
            value={draft.requiredXp}
            onChange={(requiredXp) => update({ requiredXp })}
          />
          <CategoryBalance
            categories={categories}
            label="XP balance"
            emptyLabel="Whole context"
            value={draft.requiredXpCategoryId}
            onChange={(requiredXpCategoryId) =>
              update({ requiredXpCategoryId })
            }
          />
        </>
      )}
    </>
  )
}

export function CategoryBalance({
  label,
  emptyLabel,
  value,
  categories,
  onChange,
}: {
  label: string
  emptyLabel: string
  value: number | null
  categories: Choice[]
  onChange: (value: number | null) => void
}) {
  if (!categories.length && value === null) {
    return null
  }

  const options: Array<[number | null, string]> = [[null, emptyLabel]]

  if (value !== null && !categories.some((category) => category.id === value)) {
    options.push([value, `Category #${value}`])
  }

  for (const { id, name } of categories) {
    options.push([id, name])
  }

  return (
    <InspectorSelect
      label={label}
      value={value}
      options={options}
      onChange={onChange}
    />
  )
}
