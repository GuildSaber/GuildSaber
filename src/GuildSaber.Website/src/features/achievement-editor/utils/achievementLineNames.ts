import type { AchievementLineDefinitionResponse, LineSummary } from "@/client"

export function achievementLineNames(
  lines: ReadonlyArray<AchievementLineDefinitionResponse | LineSummary>,
) {
  const names = new Map<number, string>()

  for (const line of lines) {
    const ids =
      "achievementIds" in line ? line.achievementIds : line.checkpointIds

    for (const id of ids ?? []) {
      const previous = names.get(id)
      names.set(id, previous ? `${previous}, ${line.name}` : line.name)
    }
  }

  return names
}
