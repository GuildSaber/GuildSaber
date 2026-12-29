import type {
  AchievementEdit,
  CategoryFilter,
  Requirement,
  SaveAchievement,
} from "@/client"
import {
  RequirementType,
  CategoryFilterType,
} from "@/features/achievement-editor/utils/achievementTypes"

const maxPassCount = 0xffff_ffff
const maxDiscordRoleId = (1n << 64n) - 1n

export const ACHIEVEMENT_NAME_MAX_LENGTH = 32

interface RequirementDraft {
  type: Requirement["type"]
  count: string
  minStar: string
  maxStar: string
  requiredXp: string
  requiredXpCategoryId: number | null
  perPassXp: string
  filter: CategoryFilter["type"]
  categoryIds: number[]
}

export interface GroupDraft {
  key: string
  count: string
  ids: number[]
}

export interface AchievementDraft {
  name: string
  color: number
  hidden: boolean
  excludeFromRankedMaps: boolean
  role: string
  reward: string
  rewardCategoryId: number | null
  requirement: RequirementDraft
  groups: GroupDraft[]
}

export function hasPassRequirement(type: Requirement["type"]) {
  return (
    type === RequirementType.RankedMapList ||
    type === RequirementType.DiffStar ||
    type === RequirementType.AccStar
  )
}

export function changeRequirement(
  draft: AchievementDraft,
  requirement: RequirementDraft,
) {
  const keepExclusion =
    requirement.type === draft.requirement.type ||
    hasPassRequirement(requirement.type)

  return {
    requirement,
    excludeFromRankedMaps: keepExclusion && draft.excludeFromRankedMaps,
  }
}

export const opaqueColor = (hex: string) =>
  Number.parseInt(`ff${hex.slice(1)}`, 16) - 0x1_0000_0000

export const achievementDraft = (
  achievement?: AchievementEdit,
): AchievementDraft => {
  const requirement = achievement?.requirement
  const pass =
    requirement && "requiredPassCount" in requirement ? requirement : undefined
  const filter = pass?.categoryFilter
  const stars =
    requirement && "minStar" in requirement ? requirement : undefined

  return {
    name: achievement?.info.name ?? "",
    color: achievement
      ? Number(achievement.info.color)
      : opaqueColor("#527bea"),
    hidden: achievement?.hideUntilEarned ?? false,
    excludeFromRankedMaps: achievement?.excludeFromRankedMaps ?? false,
    role: achievement?.discordBindings?.roleId ?? "",
    reward: String(achievement?.completionReward?.amount ?? ""),
    rewardCategoryId: achievement?.completionReward?.categoryId ?? null,
    requirement: {
      type: requirement?.type ?? RequirementType.Milestone,
      count: String(pass?.requiredPassCount ?? 1),
      minStar: String(stars?.minStar ?? 0),
      maxStar: String(stars?.maxStar ?? ""),
      requiredXp:
        requirement?.type === RequirementType.XpThreshold
          ? String(requirement.requiredXp)
          : "",
      requiredXpCategoryId:
        requirement?.type === RequirementType.XpThreshold
          ? (requirement.requiredXpCategoryId ?? null)
          : null,
      perPassXp: String(pass?.perPassXp ?? ""),
      filter: filter?.type ?? CategoryFilterType.AllMaps,
      categoryIds: filter && "categoryIds" in filter ? filter.categoryIds : [],
    },
    groups:
      achievement?.prerequisiteGroups.map((group) => ({
        key: `saved-${group.id}`,
        count: String(group.requiredCount),
        ids: group.achievementIds,
      })) ?? [],
  }
}

const parseDecimal = (value: string) => {
  const normalized = value.trim().replace(",", ".")

  return /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?$/i.test(normalized)
    ? Number(normalized)
    : NaN
}

const isNonNegativeFloat = (value: number) =>
  value >= 0 && Number.isFinite(Math.fround(value))
const optionalDecimal = (value: string) =>
  value.trim() === "" ? null : parseDecimal(value)
const inIntegerRange = (value: string, min: number, max: number) =>
  value.trim() !== "" &&
  Number.isInteger(Number(value)) &&
  Number(value) >= min &&
  Number(value) <= max

export const buildAchievementRequest = (
  draft: AchievementDraft,
  savedName?: string,
):
  | { body: SaveAchievement }
  | { error: string; section: "details" | "prerequisites" } => {
  const detailsError = (error: string) => ({
    error,
    section: "details" as const,
  })
  const trimmedName = draft.name.trim()
  const name = draft.name === savedName ? draft.name : trimmedName

  if (!trimmedName) {
    return detailsError("Enter a name for the achievement.")
  }

  if (name.length > ACHIEVEMENT_NAME_MAX_LENGTH) {
    return detailsError(
      `The achievement name must be at most ${ACHIEVEMENT_NAME_MAX_LENGTH} characters.`,
    )
  }

  if (draft.role) {
    const roleId = /^\d{1,20}$/.test(draft.role) ? BigInt(draft.role) : 0n

    if (roleId < 1n || roleId > maxDiscordRoleId) {
      return detailsError("Enter a valid Discord role ID or leave it blank.")
    }
  }

  const reward = optionalDecimal(draft.reward)

  if (reward !== null && !isNonNegativeFloat(reward)) {
    return detailsError("Completion XP must be a non-negative number.")
  }

  for (const [index, group] of draft.groups.entries()) {
    if (!inIntegerRange(group.count, 1, group.ids.length)) {
      return {
        error: `Group ${index + 1} needs at least one achievement and a minimum within the number selected.`,
        section: "prerequisites",
      }
    }

    if (new Set(group.ids).size !== group.ids.length) {
      return {
        error: `Select each achievement at most once in group ${index + 1}.`,
        section: "prerequisites",
      }
    }
  }

  const rule = draft.requirement
  let requirement: Requirement = { type: RequirementType.Milestone }

  if (rule.type === RequirementType.XpThreshold) {
    const requiredXp = parseDecimal(rule.requiredXp)

    if (!isNonNegativeFloat(requiredXp)) {
      return detailsError("Enter a non-negative XP threshold.")
    }

    requirement = {
      type: RequirementType.XpThreshold,
      requiredXp,
      requiredXpCategoryId: rule.requiredXpCategoryId,
    }
  } else if (rule.type !== RequirementType.Milestone) {
    if (!inIntegerRange(rule.count, 0, maxPassCount)) {
      return detailsError(
        "Pass count must be a whole number between 0 and 4,294,967,295.",
      )
    }

    const perPassXp = optionalDecimal(rule.perPassXp)

    if (perPassXp !== null && !isNonNegativeFloat(perPassXp)) {
      return detailsError("XP per pass must be non-negative.")
    }

    const { filter } = rule
    const categoryFilter: CategoryFilter =
      filter === CategoryFilterType.AnySelected ||
      filter === CategoryFilterType.AllSelected
        ? { type: filter, categoryIds: rule.categoryIds }
        : { type: filter }

    if ("categoryIds" in categoryFilter) {
      if (!categoryFilter.categoryIds.length) {
        return detailsError("Select at least one map category.")
      }

      if (
        new Set(categoryFilter.categoryIds).size !==
        categoryFilter.categoryIds.length
      ) {
        return detailsError("Select each map category at most once.")
      }
    }

    const pass = {
      requiredPassCount: Number(rule.count),
      categoryFilter:
        filter === CategoryFilterType.AllMaps ? null : categoryFilter,
      perPassXp,
    }

    if (rule.type === RequirementType.RankedMapList) {
      requirement = { type: RequirementType.RankedMapList, ...pass }
    } else {
      const minStar = parseDecimal(rule.minStar)
      const maxStar = optionalDecimal(rule.maxStar)

      if (!isNonNegativeFloat(minStar)) {
        return detailsError("Enter a non-negative minimum star rating.")
      }

      if (maxStar !== null && !isNonNegativeFloat(maxStar)) {
        return detailsError("Maximum stars must be non-negative.")
      }

      if (maxStar !== null && Math.fround(maxStar) <= Math.fround(minStar)) {
        return detailsError("Maximum stars must exceed the minimum.")
      }

      const stars = { minStar, maxStar, ...pass }
      requirement =
        rule.type === RequirementType.AccStar
          ? { type: RequirementType.AccStar, ...stars }
          : { type: RequirementType.DiffStar, ...stars }
    }
  }

  return {
    body: {
      info: { name, color: draft.color },
      requirement,
      hideUntilEarned: draft.hidden,
      excludeFromRankedMaps: draft.excludeFromRankedMaps,
      discordBindings: draft.role ? { roleId: draft.role } : null,
      completionReward:
        reward === null
          ? null
          : { amount: reward, categoryId: draft.rewardCategoryId },
      prerequisiteGroups: draft.groups.map((group) => ({
        requiredCount: Number(group.count),
        achievementIds: group.ids,
      })),
    },
  }
}
