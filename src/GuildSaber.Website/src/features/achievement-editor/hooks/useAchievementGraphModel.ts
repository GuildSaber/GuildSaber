import type { AchievementLineDefinition } from "@/client"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import type { AchievementGraphConfiguration } from "@/features/achievement-editor/hooks/useAchievementGraph"
import {
  getEditorCoverUrl,
  achievementNameQualifiers,
  byName,
  colorHex,
  describeRequirement,
} from "@/features/achievement-editor/utils"
import { useMemo } from "react"

interface GraphPreview {
  editingLineId?: GraphAchievementLine["id"]
  linePreview: AchievementLineDefinition | null
  coverRevisions: Readonly<Record<number, number>>
  lineCoverRevisions: Readonly<Record<number, number>>
}

export const useAchievementGraphModel = (
  graph: AchievementGraphConfiguration,
  { editingLineId, linePreview, coverRevisions, lineCoverRevisions }: GraphPreview,
) => {
  const nameQualifiers = useMemo(
    () => achievementNameQualifiers(graph.achievements, graph.lines),
    [graph.achievements, graph.lines],
  )
  const achievements = useMemo(
    () =>
      graph.achievements.map((achievement) => ({
        id: achievement.id,
        name: achievement.info.name,
        color: achievement.info.color,
        nameQualifier: nameQualifiers.get(achievement.id),
        coverUrl: getEditorCoverUrl("achievement", achievement.id, coverRevisions[achievement.id]),
        hidden: achievement.hideUntilEarned,
        requirementType: achievement.requirement.type,
        requirementLabel: describeRequirement(achievement.requirement, graph.categories),
        badgeLabel: describeRequirement(achievement.requirement, graph.categories, true),
        prerequisiteGroups: achievement.prerequisiteGroups,
      })),
    [graph.achievements, graph.categories, nameQualifiers, coverRevisions],
  )
  const achievementChoices = useMemo(
    () =>
      achievements
        .map((achievement) => ({
          id: achievement.id,
          name: achievement.nameQualifier ? `${achievement.name} · ${achievement.nameQualifier}` : achievement.name,
          color: colorHex(achievement.color),
          detail: achievement.requirementLabel,
          hidden: achievement.hidden,
        }))
        .sort(byName),
    [achievements],
  )
  const categoryChoices = useMemo(
    () =>
      graph.categories
        .flatMap((category) =>
          category.id === undefined
            ? []
            : [
                {
                  id: category.id,
                  name: category.info?.name ?? `Category #${category.id}`,
                },
              ],
        )
        .sort(byName),
    [graph.categories],
  )

  const graphLines = useMemo<GraphAchievementLine[]>(() => {
    const previewName = linePreview?.name.trim() ?? ""
    const saved = graph.lines.map((line) => {
      const preview = editingLineId === line.id ? linePreview : null

      return {
        ...line,
        name: preview && previewName ? previewName : line.name,
        achievementIds: preview?.achievementIds ?? line.achievementIds,
        coverUrl: getEditorCoverUrl("line", line.id, lineCoverRevisions[line.id]),
      }
    })

    return editingLineId === "draft"
      ? [
          ...saved,
          {
            id: "draft",
            name: previewName || "New achievement line",
            achievementIds: linePreview?.achievementIds ?? [],
          },
        ]
      : saved
  }, [editingLineId, graph.lines, lineCoverRevisions, linePreview])

  return { achievements, graphLines, achievementChoices, categoryChoices }
}
