import { ChevronDown, EyeOff } from "lucide-react"
import { useState } from "react"
import type { AchievementSummary, Category, Visible } from "@/client"
import { RequirementType } from "@/features/achievement-editor/utils/achievementTypes"
import {
  describeRequirement,
  MapAchievementsDetails,
} from "@/features/maps/components/MapAchievements/MapAchievementsDetails"
import { MapAchievementsIcon } from "@/features/maps/components/MapAchievements/MapAchievementsIcon"
import { MapAchievementsProgress } from "@/features/maps/components/MapAchievements/MapAchievementsProgress"
import { cn } from "@/lib/utils"
import { decimalToHex } from "@/utils/color"

interface MapAchievementsItemProps {
  achievement: AchievementSummary
  progress?: Visible
  categories?: Category[]
}

export const MapAchievementsItem = ({
  achievement,
  progress,
  categories,
}: MapAchievementsItemProps) => {
  const [open, setOpen] = useState(false)

  const { id, info, completionReward, hideUntilEarned } = achievement
  const color = decimalToHex(Number(info.color))
  const details = describeRequirement(achievement)
  const passCount =
    progress?.requirement.type === RequirementType.Pass
      ? Number(progress.requirement.passCount)
      : undefined
  const detailsId = `achievement-${id}-details`

  const earnedXp =
    (completionReward?.amount ?? 0) +
    (details?.perPassXp ?? 0) * (passCount ?? 0)

  const toggle = () => setOpen((value) => !value)

  return (
    <li
      className={cn(
        "rounded-md border",
        hideUntilEarned && "border-amber-400/50 bg-amber-400/5",
      )}
    >
      <button
        type="button"
        aria-expanded={open}
        aria-controls={detailsId}
        onClick={toggle}
        className={cn(
          "flex w-full gap-3 rounded-md p-2.5 text-left",
          hideUntilEarned ? "hover:bg-amber-400/10" : "hover:bg-foreground/5",
        )}
      >
        <MapAchievementsIcon id={id} color={color} />

        <div className="min-w-0 flex-1 space-y-1">
          <div className="flex items-start gap-1.5">
            <p
              className={cn(
                "min-w-0 text-sm font-semibold wrap-anywhere",
                !open && "truncate",
              )}
              style={{ color }}
            >
              {info.name}
            </p>
            {hideUntilEarned && (
              <EyeOff
                aria-label="Secret achievement"
                className="mt-0.75 size-3.5 shrink-0 text-amber-400"
              />
            )}
          </div>

          {details && (
            <MapAchievementsProgress
              earned={progress?.isEarned}
              earnedXp={earnedXp}
              current={passCount}
              required={details.passCount}
              color={color}
            />
          )}
        </div>

        <ChevronDown
          aria-hidden
          className={cn(
            "mt-0.5 size-4 shrink-0 self-start text-muted-foreground transition-transform",
            open && "rotate-180",
          )}
        />
      </button>

      {open && (
        <MapAchievementsDetails
          id={detailsId}
          achievement={achievement}
          passCount={passCount}
          categories={categories}
        />
      )}
    </li>
  )
}
