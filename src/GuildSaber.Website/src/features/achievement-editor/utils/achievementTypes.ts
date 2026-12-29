import type {
  CategoryFilter,
  CheckpointProgress,
  DeletionReference,
  Item,
  ProfileItemProgress,
  Requirement,
  RequirementProgress,
} from "@/client"

type TypeNames<T extends { type: string }> = { [Name in T["type"]]: Name }

export const RequirementType = {
  RankedMapList: "RankedMapList",
  DiffStar: "DiffStar",
  AccStar: "AccStar",
  XpThreshold: "XpThreshold",
  Milestone: "Milestone",
  Pass: "Pass",
} as const satisfies TypeNames<Requirement | RequirementProgress>

export const CategoryFilterType = {
  AllMaps: "AllMaps",
  Uncategorized: "Uncategorized",
  AnyTagged: "AnyTagged",
  AnySelected: "AnySelected",
  AllSelected: "AllSelected",
} as const satisfies TypeNames<CategoryFilter>

export const CheckpointVisibility = {
  Hidden: "Hidden",
  Visible: "Visible",
} as const satisfies TypeNames<CheckpointProgress>

export const ProfileItemType = {
  Achievement: "Achievement",
  Line: "Line",
} as const satisfies TypeNames<Item | ProfileItemProgress>

export const DeletionReferenceType = {
  Prerequisite: "Prerequisite",
  LineCheckpoint: "LineCheckpoint",
  DefaultProfileItem: "DefaultProfileItem",
  MapPoolCategory: "MapPoolCategory",
  RequiredXpCategory: "RequiredXpCategory",
  CompletionXpCategory: "CompletionXpCategory",
} as const satisfies TypeNames<DeletionReference>
