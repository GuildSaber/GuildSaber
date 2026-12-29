import { meanBy, sumBy } from "remeda"
import type {
  Category,
  LineProgress,
  MemberAchievementProgress,
} from "@/client"
import {
  ProfileItemType,
  CheckpointVisibility,
} from "@/features/achievement-editor/utils/achievementTypes"

export const skillEquilibrium = (
  categories: Category[],
  contextId: number,
  {
    mainLine,
    profileItems,
  }: Pick<MemberAchievementProgress, "mainLine" | "profileItems">,
) => {
  const lines = new Map<string, LineProgress | null>()

  for (const item of profileItems) {
    if (
      item.type !== ProfileItemType.Line ||
      item.progress.id === mainLine?.id
    ) {
      continue
    }

    const key = item.progress.name.toUpperCase()
    lines.set(key, lines.has(key) ? null : item.progress)
  }

  const levels: Array<{ name: string; level: number }> = []

  for (const category of categories) {
    if (category.contextId !== contextId) {
      continue
    }

    const name = category.info?.name
    const key = name?.toUpperCase() ?? ""
    const line = lines.get(key)

    if (!name || !line) {
      return
    }

    // A line can only count for one category, even when names differ only by case.
    lines.delete(key)

    const checkpoint = line.current ?? line.next

    if (checkpoint?.type !== CheckpointVisibility.Visible) {
      return
    }

    const match = /^Lvl (\d+)(?:\s+\S.*)?$/i.exec(
      checkpoint.achievement.info.name,
    )

    if (!match || Number(match[1]) > 0xffff_ffff) {
      return
    }

    levels.push({ name, level: line.current ? Number(match[1]) : 0 })
  }

  if (levels.length < 2) {
    return
  }

  const average = meanBy(levels, ({ level }) => level)
  const squares = sumBy(levels, ({ level }) => (level - average) ** 2)
  const deviation = Math.sqrt(squares / (levels.length - 1))
  const equilibrium =
    average === 0 ? 100 : Math.max(0, 100 - (deviation * 100) / average)

  return { average, equilibrium, levels }
}

export const equilibriumDots = (equilibrium: number) => {
  const dots = Math.min(5, Math.max(0, equilibrium / 20))
  const floor = Math.floor(dots)

  // .NET Math.Round resolves exact half steps to the nearest even integer.
  return dots - floor === 0.5 && floor % 2 === 0 ? floor : Math.round(dots)
}
