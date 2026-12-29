import type { CheckpointProgressVisible, LineProgress } from "@/client"
import {
  CheckpointVisibility,
  RequirementType,
} from "@/features/achievement-editor/utils/achievementTypes"

export type ProfileTile =
  | { line: LineProgress; compact?: boolean }
  | { checkpoint: CheckpointProgressVisible }

const tileContent = (tile: ProfileTile) => {
  if ("checkpoint" in tile) {
    return {
      current: tile.checkpoint,
      next: null,
      subtitle: tile.checkpoint.isEarned ? "Earned" : "In progress",
    }
  }

  const { current, next, name, nextXpStart } = tile.line

  return {
    current,
    next,
    subtitle: !current && next ? `Next ${name}` : name,
    xpStart: nextXpStart ?? 0,
    headline: !tile.compact,
  }
}

export const describeTile = (tile: ProfileTile) => {
  const content = tileContent(tile)
  const { current, next } = content

  const displayed = current ?? next
  const achievement =
    displayed?.type === CheckpointVisibility.Visible
      ? displayed.achievement
      : undefined
  const fallback = displayed ? "Secret achievement" : "No checkpoints"

  return {
    ...content,
    achievement,
    title: achievement?.info.name ?? fallback,
    hasDetails:
      current?.type === CheckpointVisibility.Visible ||
      next?.type === CheckpointVisibility.Visible,
  }
}

const number = new Intl.NumberFormat("en", { maximumFractionDigits: 2 })

const percent = (value: number, total: number) =>
  total > 0 ? Math.min(100, Math.max(0, (value / total) * 100)) : undefined

type Checkpoint = Pick<
  CheckpointProgressVisible,
  "requirement" | "unsatisfiedPrerequisiteGroups"
>

export const checkpointProgress = (
  { requirement, unsatisfiedPrerequisiteGroups }: Checkpoint,
  xpStart = 0,
) => {
  switch (requirement.type) {
    case RequirementType.XpThreshold: {
      const { currentXp, requiredXp } = requirement

      return {
        percent: percent(currentXp - xpStart, requiredXp - xpStart),
        label: `${number.format(currentXp)} / ${number.format(requiredXp)} XP`,
      }
    }

    case RequirementType.Pass: {
      const passes = Number(requirement.passCount)
      const required = Number(requirement.requiredPassCount)

      return {
        percent: percent(passes, required),
        label: required
          ? `${number.format(passes)} / ${number.format(required)} passes`
          : `${number.format(passes)} passes`,
      }
    }

    case RequirementType.Milestone: {
      // Completed groups are omitted, so there is no overall percentage.
      const remaining = unsatisfiedPrerequisiteGroups.length

      return {
        percent: undefined,
        label:
          remaining === 1
            ? "1 group remaining"
            : `${remaining} groups remaining`,
      }
    }
  }
}
