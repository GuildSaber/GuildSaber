import { Input } from "@/components/ui/input"
import type { AchievementDraft } from "@/features/achievement-editor/achievementDraft"
import {
  ChoicePicker,
  InspectorField,
  InspectorSelect,
  SelectedChoices,
  type Choice,
} from "@/features/achievement-editor/components/InspectorControls"
import { categoryFilterNames, requirementNames } from "@/features/achievement-editor/utils"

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
  const update = (partial: Partial<AchievementDraft["requirement"]>) => onChange({ ...draft, ...partial })
  const isStarRange = draft.type === "DiffStar" || draft.type === "AccStar"
  const hasPassCount = isStarRange || draft.type === "RankedMapList"
  const hasCategoryList = draft.filter === "AnySelected" || draft.filter === "AllSelected"

  return (
    <>
      <InspectorField
        label="Requirement"
        hint={creating ? undefined : "The requirement type is set when the achievement is created."}
      >
        {(field) => (
          <InspectorSelect
            {...field}
            value={draft.type}
            disabled={!creating}
            onChange={(event) => update({ type: event.target.value as AchievementDraft["requirement"]["type"] })}
          >
            {Object.entries(requirementNames).map(([value, label]) => (
              <option value={value} key={value}>
                {label}
              </option>
            ))}
          </InspectorSelect>
        )}
      </InspectorField>
      {draft.type === "RankedMapList" && (
        <p className="text-muted-foreground text-xs leading-relaxed">
          Associate individual maps with this achievement through the map ranking workflow.
        </p>
      )}
      {hasPassCount && (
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
                  update({ filter: event.target.value as AchievementDraft["requirement"]["filter"] })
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
                  onRemove={(id) => update({ categoryIds: draft.categoryIds.filter((candidate) => candidate !== id) })}
                />
              </div>
              <ChoicePicker
                label="Add category"
                searchLabel="Find a map category"
                choices={categories.filter((category) => !draft.categoryIds.includes(category.id))}
                onChoose={(id) => update({ categoryIds: [...draft.categoryIds, id] })}
              />
              {!categories.length && (
                <p className="text-muted-foreground text-xs">This context has no map categories.</p>
              )}
            </>
          )}
          <InspectorField label="XP per pass" hint="Optional XP for every qualifying pass.">
            {(field) => (
              <Input
                {...field}
                inputMode="decimal"
                placeholder="No XP per pass"
                value={draft.perPassXp}
                onChange={(event) => update({ perPassXp: event.target.value })}
              />
            )}
          </InspectorField>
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
            onChange={(requiredXpCategoryId) => update({ requiredXpCategoryId })}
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
}) => (
  <InspectorField label={label}>
    {(field) => (
      <InspectorSelect
        {...field}
        value={value ?? ""}
        onChange={(event) => onChange(event.target.value === "" ? null : Number(event.target.value))}
      >
        <option value="">{emptyLabel}</option>
        {value !== null && !categories.some((category) => category.id === value) && (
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
