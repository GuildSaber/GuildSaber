import { LockKeyhole } from "lucide-react"
import { Input } from "@/components/ui/input"
import {
  ChoicePicker,
  InspectorField,
  InspectorSelect,
  SelectedChoices,
  type Choice,
} from "@/features/achievement-editor/components/InspectorControls"
import {
  categoryFilterNames,
  requirementNames,
} from "@/features/achievement-editor/utils/achievementDisplay"
import {
  hasPassRequirement,
  type AchievementDraft,
} from "@/features/achievement-editor/utils/achievementDraft"

export const RequirementFields = ({
  draft,
  creating,
  categories,
  onChange,
}: {
  draft: AchievementDraft["requirement"]
  creating: boolean
  categories: Choice[]
  onChange: (next: AchievementDraft["requirement"]) => void
}) => {
  const update = (partial: Partial<AchievementDraft["requirement"]>) =>
    onChange({ ...draft, ...partial })
  const isStarRange = draft.type === "DiffStar" || draft.type === "AccStar"
  const hasPassCount = hasPassRequirement(draft.type)
  const hasCategoryList =
    draft.filter === "AnySelected" || draft.filter === "AllSelected"

  return (
    <>
      {creating ? (
        <InspectorField
          label="Requirement"
          hint="You can’t change the type after creation."
        >
          {(field) => (
            <InspectorSelect
              {...field}
              value={draft.type}
              onChange={(event) =>
                update({
                  type: event.target
                    .value as AchievementDraft["requirement"]["type"],
                })
              }
            >
              {Object.entries(requirementNames).map(([value, label]) => (
                <option value={value} key={value}>
                  {label}
                </option>
              ))}
            </InspectorSelect>
          )}
        </InspectorField>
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
      {draft.type === "RankedMapList" && (
        <p className="text-xs text-muted-foreground">
          Choose eligible maps when ranking them.
        </p>
      )}
      {hasPassCount && (
        <div className="grid grid-cols-2 gap-3">
          <InspectorField label="Required passes">
            {(field) => (
              <Input
                {...field}
                type="number"
                min={0}
                max={0xffff_ffff}
                step={1}
                value={draft.count}
                onChange={(event) => update({ count: event.target.value })}
              />
            )}
          </InspectorField>
          <InspectorField label="XP per pass">
            {(field) => (
              <Input
                {...field}
                inputMode="decimal"
                placeholder="None"
                value={draft.perPassXp}
                onChange={(event) => update({ perPassXp: event.target.value })}
              />
            )}
          </InspectorField>
        </div>
      )}
      {isStarRange && (
        <div className="grid grid-cols-2 gap-2">
          <InspectorField label="Min. stars" hint="Inclusive">
            {(field) => (
              <Input
                {...field}
                inputMode="decimal"
                value={draft.minStar}
                onChange={(event) => update({ minStar: event.target.value })}
              />
            )}
          </InspectorField>
          <InspectorField label="Max. stars" hint="Exclusive">
            {(field) => (
              <Input
                {...field}
                inputMode="decimal"
                placeholder="No limit"
                value={draft.maxStar}
                onChange={(event) => update({ maxStar: event.target.value })}
              />
            )}
          </InspectorField>
        </div>
      )}
      {hasPassCount && (
        <>
          <InspectorField label="Map pool">
            {(field) => (
              <InspectorSelect
                {...field}
                value={draft.filter}
                onChange={(event) =>
                  update({
                    filter: event.target
                      .value as AchievementDraft["requirement"]["filter"],
                  })
                }
              >
                {Object.entries(categoryFilterNames).map(([value, label]) => (
                  <option value={value} key={value}>
                    {label}
                  </option>
                ))}
              </InspectorSelect>
            )}
          </InspectorField>
          {hasCategoryList && (
            <>
              <div className="flex flex-wrap gap-1">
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
              </div>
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
                <p className="text-xs text-muted-foreground">
                  This context has no map categories.
                </p>
              )}
            </>
          )}
        </>
      )}
      {draft.type === "XpThreshold" && (
        <>
          <InspectorField label="Required XP">
            {(field) => (
              <Input
                {...field}
                inputMode="decimal"
                value={draft.requiredXp}
                onChange={(event) => update({ requiredXp: event.target.value })}
              />
            )}
          </InspectorField>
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

export const CategoryBalance = ({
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
}) =>
  categories.length === 0 && value === null ? null : (
    <InspectorField label={label}>
      {(field) => (
        <InspectorSelect
          {...field}
          value={value ?? ""}
          onChange={(event) =>
            onChange(
              event.target.value === "" ? null : Number(event.target.value),
            )
          }
        >
          <option value="">{emptyLabel}</option>
          {value !== null &&
            !categories.some((category) => category.id === value) && (
              <option value={value}>Category #{value}</option>
            )}
          {categories.map((category) => (
            <option value={category.id} key={category.id}>
              {category.name}
            </option>
          ))}
        </InspectorSelect>
      )}
    </InspectorField>
  )
