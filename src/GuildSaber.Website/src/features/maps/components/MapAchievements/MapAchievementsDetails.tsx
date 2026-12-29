import type { ReactNode } from "react"
import { EyeOff, Star } from "lucide-react"
import { isNonNullish, isDefined } from "remeda"
import type { AchievementSummary, Category } from "@/client"
import { Badge } from "@/components/Badge"
import { RequirementType } from "@/features/achievement-editor/utils/achievementTypes"

const FILTER_LABELS = {
  AllMaps: undefined,
  Uncategorized: "Uncategorized only",
  AnyTagged: "Any category",
  AnySelected: "Any of",
  AllSelected: "All of",
} as const

const starRange = (min: number, max?: number | null) => {
  if (isNonNullish(max)) {
    return `${min}–${max}`
  }

  return min > 0 ? `${min}+` : undefined
}

export const describeRequirement = ({ requirement }: AchievementSummary) => {
  if (
    requirement.type === RequirementType.XpThreshold ||
    requirement.type === RequirementType.Milestone
  ) {
    return undefined
  }

  const filter = requirement.categoryFilter

  return {
    passCount: Number(requirement.requiredPassCount),
    perPassXp: requirement.perPassXp,
    stars:
      requirement.type === RequirementType.RankedMapList
        ? undefined
        : starRange(requirement.minStar, requirement.maxStar),
    filterLabel: filter ? FILTER_LABELS[filter.type] : undefined,
    categoryIds: filter && "categoryIds" in filter ? filter.categoryIds : [],
  }
}

const categoryName = (categories?: Category[]) => (categoryId: number) =>
  categories?.find((category) => category.id === categoryId)?.info?.name ??
  `#${categoryId}`

const DetailRow = ({
  label,
  children,
}: {
  label: string
  children: ReactNode
}) => (
  <div className="flex gap-3">
    <dt className="w-20 shrink-0 text-muted-foreground">{label}</dt>
    <dd className="min-w-0 flex-1">{children}</dd>
  </div>
)

interface MapAchievementsDetailsProps {
  id: string
  achievement: AchievementSummary
  passCount?: number
  categories?: Category[]
}

export const MapAchievementsDetails = ({
  id,
  achievement,
  passCount,
  categories,
}: MapAchievementsDetailsProps) => {
  const details = describeRequirement(achievement)
  const getCategoryName = categoryName(categories)

  const rewards = [
    details?.perPassXp &&
      `+${details.perPassXp.toLocaleString("en")} XP per pass`,
    achievement.completionReward &&
      `+${achievement.completionReward.amount.toLocaleString("en")} XP on completion`,
  ].filter((reward) => typeof reward === "string")

  return (
    <div id={id} className="space-y-2 px-2.5 pb-2.5 text-xs">
      {achievement.hideUntilEarned && (
        <p className="flex items-center gap-1.5 text-amber-400">
          <EyeOff aria-hidden className="size-3.5 shrink-0" /> Hidden
          achievement, revealed because you earned it.
        </p>
      )}

      <p className="pt-1 text-[10px] font-semibold tracking-wider text-muted-foreground uppercase">
        Requirements
      </p>
      <dl className="space-y-1.5">
        {details && details.passCount > 0 && (
          <DetailRow label="Passes">
            <span className="tabular-nums">
              {isDefined(passCount) &&
                `${Math.min(passCount, details.passCount).toLocaleString("en")} / `}
              {details.passCount.toLocaleString("en")}
            </span>
          </DetailRow>
        )}

        {details?.passCount === 0 && isDefined(passCount) && (
          <DetailRow label="Passes">{passCount.toLocaleString("en")}</DetailRow>
        )}

        {details?.stars && (
          <DetailRow label="Stars">
            <span className="flex items-center gap-1">
              <Star aria-hidden className="size-3" /> {details.stars}
            </span>
          </DetailRow>
        )}

        {details?.filterLabel && (
          <DetailRow label="Categories">
            <span className="text-muted-foreground">{details.filterLabel}</span>

            {details.categoryIds.length > 0 && (
              <div className="mt-1 flex flex-wrap gap-1">
                {details.categoryIds.map((categoryId) => (
                  <Badge
                    key={categoryId}
                    className="text-xs md:px-1.5 md:py-0.5"
                  >
                    {getCategoryName(categoryId)}
                  </Badge>
                ))}
              </div>
            )}
          </DetailRow>
        )}

        {rewards.length > 0 && (
          <DetailRow label="Rewards">
            {rewards.map((reward) => (
              <p key={reward} className="text-emerald-400">
                {reward}
              </p>
            ))}
          </DetailRow>
        )}
      </dl>
    </div>
  )
}
