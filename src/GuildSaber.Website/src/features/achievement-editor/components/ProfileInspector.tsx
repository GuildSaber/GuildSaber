import { Contact, Flag, Medal, Route } from "lucide-react"
import { isNonNullish, swapIndices } from "remeda"
import type {
  AchievementLineDefinitionResponse,
  Defaults,
  Item,
} from "@/client"
import { FieldSet, FieldDescription } from "@/components/ui/field"
import {
  ChoicePicker,
  choicesById,
  type Choice,
} from "@/features/achievement-editor/components/InspectorControls"
import { InspectorForm } from "@/features/achievement-editor/components/InspectorForm"
import { OrderedItemActions } from "@/features/achievement-editor/components/OrderedItemActions"
import {
  useInspectorDraft,
  type InspectorDraft,
} from "@/features/achievement-editor/hooks/useInspectorDraft"
import { byName } from "@/features/achievement-editor/utils/achievementDisplay"
import { ProfileItemType } from "@/features/achievement-editor/utils/achievementTypes"

interface Props {
  profile: Defaults
  lines: AchievementLineDefinitionResponse[]
  achievements: Array<Choice & { hidden: boolean }>
  busy: boolean
  initialDraft?: InspectorDraft<Item[]>
  onDraftChange: (draft: InspectorDraft<Item[]> | null) => void
  onClose: () => void
  onDiscard: () => void
  onSave: (items: Item[]) => Promise<void>
}

export const ProfileInspector = ({
  profile,
  lines,
  achievements,
  busy,
  initialDraft,
  onDraftChange,
  onClose,
  onDiscard,
  onSave,
}: Props) => {
  const { draft, dirty, changedRemotely, setDraft, error, run } =
    useInspectorDraft(profile.items, {
      initialDraft,
      picking: false,
      onDraftChange,
    })

  const linesById = choicesById(lines)
  const achievementsById = choicesById(achievements)
  const main = isNonNullish(profile.mainLineId)
    ? linesById.get(profile.mainLineId)
    : undefined

  const selectedLines = new Set(
    draft.flatMap((item) =>
      item.type === ProfileItemType.Line ? [item.lineId] : [],
    ),
  )
  const selectedAchievements = new Set(
    draft.flatMap((item) =>
      item.type === ProfileItemType.Achievement ? [item.achievementId] : [],
    ),
  )

  const availableLines = lines
    .filter((line) => !selectedLines.has(line.id))
    .sort(byName)
    .map((line) => ({
      id: line.id,
      name: line.name,
      detail: line.id === profile.mainLineId ? "Main line" : undefined,
    }))
  const availableAchievements = achievements.filter(
    (achievement) => !selectedAchievements.has(achievement.id),
  )

  return (
    <InspectorForm
      title="Profile defaults"
      icon={<Contact className="size-5" />}
      error={error}
      warning={
        changedRemotely
          ? "The profile items changed while you were editing. Discard your edits and reopen to see the latest order."
          : undefined
      }
      dirty={dirty}
      busy={busy}
      saveDisabled={changedRemotely}
      onClose={onClose}
      onDiscard={onDiscard}
      onSave={() =>
        void run(
          () => onSave(draft),
          "The profile defaults could not be saved.",
        )
      }
    >
      <div className="flex-1 lg:min-h-0 lg:overflow-y-auto">
        <FieldSet disabled={busy} className="min-w-0 gap-4 p-4 max-lg:pr-8">
          <FieldDescription className="text-xs">
            Choose which lines and achievements appear on member profiles by
            default.
          </FieldDescription>
          <div className="flex items-center gap-2 rounded-md border bg-muted/50 p-3 text-xs">
            <Flag
              className="size-4 shrink-0 text-muted-foreground"
              aria-hidden="true"
            />
            <span className="text-muted-foreground">Main line</span>
            <span className="ml-auto text-right font-medium wrap-anywhere">
              {main?.name ?? "None selected"}
            </span>
          </div>
          <section
            aria-label="Profile items"
            className="@container grid min-w-0 grid-cols-1 gap-3"
          >
            <h3 className="text-sm font-semibold">
              {main ? "Below the headline" : "Profile items"}
            </h3>
            {draft.length === 0 ? (
              <FieldDescription className="text-xs">
                Add a line to show the current checkpoint, or an achievement to
                show progress.
              </FieldDescription>
            ) : (
              <ol aria-label="Ordered profile items" className="divide-y">
                {draft.map((item, index) => {
                  const line = item.type === ProfileItemType.Line
                  const id = line ? item.lineId : item.achievementId
                  const choice = line
                    ? linesById.get(id)
                    : achievementsById.get(id)
                  const name = choice?.name ?? `${item.type} #${id}`
                  const Icon = line ? Route : Medal

                  return (
                    <li
                      key={`${item.type}-${id}`}
                      className="flex min-w-0 items-center gap-1 py-1.5"
                    >
                      <span className="w-4 shrink-0 text-xs text-muted-foreground tabular-nums">
                        {index + 1}
                      </span>
                      <div className="min-w-0 flex-1">
                        <span className="block text-sm font-medium wrap-anywhere">
                          {name}
                        </span>
                        <span className="flex items-center gap-1 text-xs text-muted-foreground">
                          <Icon
                            className="size-3 shrink-0"
                            aria-hidden="true"
                          />
                          {line && id === profile.mainLineId
                            ? "Line shown in headline"
                            : item.type}
                          {choice &&
                            "hidden" in choice &&
                            choice.hidden &&
                            " (hidden until earned)"}
                        </span>
                      </div>
                      <OrderedItemActions
                        name={name}
                        index={index}
                        total={draft.length}
                        onMove={(offset) =>
                          setDraft((items) =>
                            swapIndices(items, index, index + offset),
                          )
                        }
                        onRemove={() =>
                          setDraft((items) =>
                            items.filter((_, i) => i !== index),
                          )
                        }
                      />
                    </li>
                  )
                })}
              </ol>
            )}
            <div className="flex flex-wrap gap-2 [&>button]:w-auto">
              <ChoicePicker
                label="Add line"
                searchLabel="Find a line"
                choices={availableLines}
                onChoose={(lineId) =>
                  setDraft((items) => [
                    ...items,
                    { type: ProfileItemType.Line, lineId },
                  ])
                }
              />
              <ChoicePicker
                label="Add achievement"
                searchLabel="Find an achievement"
                choices={availableAchievements}
                onChoose={(achievementId) =>
                  setDraft((items) => [
                    ...items,
                    { type: ProfileItemType.Achievement, achievementId },
                  ])
                }
              />
            </div>
          </section>
        </FieldSet>
      </div>
    </InspectorForm>
  )
}
