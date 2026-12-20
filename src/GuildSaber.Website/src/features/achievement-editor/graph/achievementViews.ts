import type { GraphAchievement, GraphAchievementLine } from "./graphLayout"

export type AchievementView = "lines" | "standalone" | "prerequisites"

export function achievementViews(
  achievements: readonly GraphAchievement[],
  lines: readonly GraphAchievementLine[],
) {
  const byId = new Map(
    achievements.map((achievement) => [achievement.id, achievement]),
  )
  const checkpoints = new Set(lines.flatMap((line) => line.achievementIds))
  const connected = new Set<number>()

  for (const achievement of achievements) {
    for (const group of achievement.prerequisiteGroups) {
      for (const id of group.achievementIds) {
        if (byId.has(id)) {
          connected.add(achievement.id)
          connected.add(id)
        }
      }
    }
  }

  return {
    byId,
    standalone: achievements.filter(({ id }) => !checkpoints.has(id)),
    prerequisites: achievements.filter(({ id }) => connected.has(id)),
    viewFor(
      id: number,
      current: AchievementView,
      destinationLines = lines,
    ): AchievementView {
      if (current === "prerequisites" && connected.has(id)) {
        return current
      }

      return destinationLines.some((line) => line.achievementIds.includes(id))
        ? "lines"
        : "standalone"
    },
  }
}
