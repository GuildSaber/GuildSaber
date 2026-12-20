import type {
  AchievementLineDefinitionResponse,
  AchievementEdit,
  Category,
  CategoryFilter,
  Requirement,
} from "@/client"
import type { AchievementCoverTarget } from "@/features/achievement-editor/api"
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
    `${directory}/${id}/cover.png${revision === undefined ? "" : `?v=${revision}`}`,
  )
}

const nameCollator = new Intl.Collator(undefined, {
  numeric: true,
  sensitivity: "base",
})

export const colorHex = (color: number | string) => decimalToHex(Number(color))

export const byName = (a: { name: string }, b: { name: string }) =>
  nameCollator.compare(a.name, b.name)

export function achievementNameQualifiers(
  achievements: readonly AchievementEdit[],
  lines: readonly AchievementLineDefinitionResponse[],
) {
  const memberships = new Map<number, string[]>()
  for (const line of lines) {
    for (const id of line.achievementIds) {
      const names = memberships.get(id) ?? []
      names.push(line.name)
      memberships.set(id, names)
    }
  }

  const nameCounts = new Map<string, number>()
  const qualifiedCounts = new Map<string, number>()
  const labels = achievements.map(({ id, info }) => {
    const name = info.name.trim().toLowerCase()
    nameCounts.set(name, (nameCounts.get(name) ?? 0) + 1)
    const lineNames = memberships.get(id)?.join(" · ") ?? ""
    const key = JSON.stringify([name, lineNames.toLowerCase()])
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
        : [`#${label.id}`, label.lineNames].filter(Boolean).join(" · "),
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
  if (requirement.type === "Milestone") {
    return "Milestone"
  }

  if (requirement.type === "XpThreshold") {
    const id = requirement.requiredXpCategoryId
    const balance =
      id === null || id === undefined
        ? "context"
        : (categories.find((c) => c.id === id)?.info?.name ?? `category #${id}`)

    return compact && (id === null || id === undefined)
      ? `${requirement.requiredXp.toLocaleString()} XP`
      : `${requirement.requiredXp.toLocaleString()} ${balance} XP`
  }

  const count = Number(requirement.requiredPassCount)
  const passes = `${count} ${count === 1 ? "pass" : "passes"}`
  const reward = requirement.perPassXp
    ? `${requirement.perPassXp.toLocaleString()} XP/pass`
    : ""
  const parts = count === 0 && reward ? [] : [passes]

  if (requirement.type !== "RankedMapList") {
    const { minStar, maxStar } = requirement
    const range =
      maxStar === undefined || maxStar === null
        ? `≥${minStar}`
        : `${minStar}–<${maxStar}`
    parts.push(
      compact && requirement.type === "DiffStar"
        ? `${range}★`
        : `${range} ${requirement.type === "DiffStar" ? "diff" : "acc"}★`,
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
      parts.push(names.join(filter.type === "AllSelected" ? " and " : " or "))
    } else {
      parts.push(categoryFilterNames[filter?.type ?? "AllMaps"])
    }
  }

  return parts.join(" · ")
}

export const categoryFilterNames: Record<CategoryFilter["type"], string> = {
  AllMaps: "All maps",
  Uncategorized: "Uncategorized maps",
  AnyTagged: "Any categorized map",
  AnySelected: "Any selected category",
  AllSelected: "All selected categories",
}
