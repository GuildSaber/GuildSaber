import { isNullish, isDefined } from "remeda"
import type {
  AchievementLineDefinitionResponse,
  AchievementEdit,
  Category,
  CategoryFilter,
  Requirement,
} from "@/client"
import type { AchievementCoverTarget } from "@/features/achievement-editor/api"
import { achievementLineNames } from "@/features/achievement-editor/utils/achievementLineNames"
import {
  RequirementType,
  CategoryFilterType,
} from "@/features/achievement-editor/utils/achievementTypes"
import { decimalToHex } from "@/utils/color"
import { getCdnUrl } from "@/utils/url"

export const getEditorCoverUrl = (
  kind: AchievementCoverTarget["kind"],
  id: number,
  revision?: number,
) => {
  const directory =
    kind === "achievement" ? "achievements" : "achievement-lines"

  return getCdnUrl(
    `${directory}/${id}/cover.png${!isDefined(revision) ? "" : `?v=${revision}`}`,
  )
}

const nameCollator = new Intl.Collator(undefined, {
  numeric: true,
  sensitivity: "base",
})

export const colorHex = (color: number | string) => decimalToHex(Number(color))

export const formatCheckpointCount = (count: number) =>
  `${count} ${count === 1 ? "checkpoint" : "checkpoints"}`

export const byName = (a: { name: string }, b: { name: string }) =>
  nameCollator.compare(a.name, b.name)

export function achievementNameQualifiers(
  achievements: readonly AchievementEdit[],
  lines: readonly AchievementLineDefinitionResponse[],
) {
  const memberships = achievementLineNames(lines)

  const nameCounts = new Map<string, number>()
  const qualifiedCounts = new Map<string, number>()

  const labels = achievements.map(({ id, info }) => {
    const name = info.name.trim().toLowerCase()
    const lineNames = memberships.get(id) ?? ""
    const key = JSON.stringify([name, lineNames.toLowerCase()])

    nameCounts.set(name, (nameCounts.get(name) ?? 0) + 1)
    qualifiedCounts.set(key, (qualifiedCounts.get(key) ?? 0) + 1)

    return { id, name, lineNames, key }
  })

  const qualifiers = new Map<number, string>()

  for (const label of labels) {
    if (nameCounts.get(label.name) === 1) {
      continue
    }

    const unique = qualifiedCounts.get(label.key) === 1
    qualifiers.set(
      label.id,
      label.lineNames && unique
        ? label.lineNames
        : [`#${label.id}`, label.lineNames].filter(Boolean).join(", "),
    )
  }

  return qualifiers
}

export const requirementNames: Record<Requirement["type"], string> = {
  RankedMapList: "Ranked map list",
  DiffStar: "Difficulty stars",
  AccStar: "Accuracy stars",
  XpThreshold: "XP threshold",
  Milestone: "Milestone",
}

export function describeRequirement(
  requirement: Requirement,
  categories: readonly Category[],
  compact = false,
): string {
  if (requirement.type === RequirementType.Milestone) {
    return "Milestone"
  }

  if (requirement.type === RequirementType.XpThreshold) {
    const id = requirement.requiredXpCategoryId
    const balance = isNullish(id)
      ? "context"
      : (categories.find((c) => c.id === id)?.info?.name ?? `category #${id}`)

    return compact && isNullish(id)
      ? `${requirement.requiredXp.toLocaleString()} XP`
      : `${requirement.requiredXp.toLocaleString()} ${balance} XP`
  }

  const count = Number(requirement.requiredPassCount)
  const passes = `${count} ${count === 1 ? "pass" : "passes"}`
  const reward = requirement.perPassXp
    ? `${requirement.perPassXp.toLocaleString()} XP/pass`
    : ""
  const parts = count === 0 && reward ? [] : [passes]

  if (requirement.type !== RequirementType.RankedMapList) {
    const { minStar, maxStar } = requirement
    const range = isNullish(maxStar) ? `≥${minStar}` : `${minStar}–<${maxStar}`
    parts.push(
      compact && requirement.type === RequirementType.DiffStar
        ? `${range}★`
        : `${range} ${requirement.type === RequirementType.DiffStar ? "diff" : "acc"}★`,
    )
  }

  if (reward && (!compact || !count)) {
    parts.push(reward)
  }

  if (!compact) {
    const filter = requirement.categoryFilter

    if (filter && "categoryIds" in filter) {
      const names = filter.categoryIds.map(
        (id) =>
          categories.find((category) => category.id === id)?.info?.name ??
          `Category #${id}`,
      )
      parts.push(
        names.join(
          filter.type === CategoryFilterType.AllSelected ? " and " : " or ",
        ),
      )
    } else {
      parts.push(
        categoryFilterNames[filter?.type ?? CategoryFilterType.AllMaps],
      )
    }
  }

  return parts.join(", ")
}

export const categoryFilterNames: Record<CategoryFilter["type"], string> = {
  AllMaps: "All maps",
  Uncategorized: "Uncategorized maps",
  AnyTagged: "Any categorized map",
  AnySelected: "Any selected category",
  AllSelected: "All selected categories",
}
