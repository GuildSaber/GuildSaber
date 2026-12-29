import type { Item } from "@/client"
import type { Choice } from "@/features/achievement-editor/components/InspectorControls"
import { ProfileItemType } from "@/features/achievement-editor/utils/achievementTypes"

const choicesById = (choices: readonly Choice[]) =>
  new Map(choices.map((choice) => [choice.id, choice]))

export function profileItems(
  items: readonly Item[],
  lines: readonly Choice[],
  achievements: readonly Choice[],
) {
  const available = {
    Line: choicesById(lines),
    Achievement: choicesById(achievements),
  }

  const pinned = items.map((item) => {
    const id =
      item.type === ProfileItemType.Line ? item.lineId : item.achievementId
    const choices = available[item.type]
    const choice = choices.get(id)

    choices.delete(id)

    return {
      key: `${item.type}-${id}`,
      id,
      type: item.type,
      name: choice?.name ?? "Unavailable item",
      detail: choice?.detail ?? item.type,
      color: choice?.color,
    }
  })

  return {
    pinned,
    lines: [...available.Line.values()],
    achievements: [...available.Achievement.values()],
  }
}
