import { Check, LockKeyhole } from "lucide-react"
import { isDefined } from "remeda"
import type {
  CheckpointProgress,
  CheckpointProgressVisible,
  PrerequisiteProgress,
} from "@/client"
import { Progress } from "@/components/ui/progress"
import {
  CheckpointVisibility,
  RequirementType,
} from "@/features/achievement-editor/utils/achievementTypes"
import { checkpointProgress } from "@/features/players/utils/checkpointProgress"
import { decimalToHex } from "@/utils/color"

interface ProgressProps {
  checkpoint: CheckpointProgressVisible
  xpStart?: number
  showName?: boolean
}

export const CheckpointBar = ({
  checkpoint,
  xpStart,
  showName,
}: ProgressProps) => {
  const { achievement } = checkpoint
  const { percent, label } = checkpointProgress(checkpoint, xpStart)

  return (
    <div className="space-y-1">
      {isDefined(percent) && (
        <Progress
          aria-label={`${achievement.info.name} progress`}
          aria-valuetext={label}
          value={percent}
          indicatorColor={decimalToHex(Number(achievement.info.color))}
          className="h-1.5 bg-foreground/10"
        />
      )}
      <p className="flex flex-wrap justify-between gap-x-1 text-xs text-muted-foreground tabular-nums">
        {showName && <span className="truncate">{achievement.info.name}</span>}
        <span>{label}</span>
      </p>
    </div>
  )
}

const Prerequisite = ({ group }: { group: PrerequisiteProgress }) => {
  const needed = Number(group.requiredCount) - Number(group.earnedCount)
  const choices = group.achievements.map((ref) =>
    ref.type === CheckpointVisibility.Visible ? ref.name : "Secret achievement",
  )

  return (
    <li>
      <span className="font-medium">Earn {needed} more</span>
      <p className="text-muted-foreground">{choices.join(", ")}</p>
    </li>
  )
}

interface Props {
  checkpoint: CheckpointProgress
  next?: boolean
  xpStart?: number
}

export const AchievementDetails = ({ checkpoint, next, xpStart }: Props) => {
  const prefix = next ? "Next " : ""

  if (checkpoint.type === CheckpointVisibility.Hidden) {
    return (
      <p className="flex items-center gap-1.5 p-3 text-muted-foreground">
        <LockKeyhole aria-hidden className="size-3.5" /> {prefix}Secret
        achievement
      </p>
    )
  }

  const { achievement, requirement, isEarned, unsatisfiedPrerequisiteGroups } =
    checkpoint

  return (
    <div className="space-y-2 p-3">
      <p className="text-sm font-semibold">
        {prefix}
        {achievement.info.name}
      </p>

      {isEarned ? (
        <p className="flex items-center gap-1 text-emerald-700 dark:text-emerald-400">
          <Check aria-hidden className="size-3.5" /> Earned
        </p>
      ) : (
        <CheckpointBar checkpoint={checkpoint} xpStart={xpStart} />
      )}

      {requirement.type === RequirementType.Pass && (
        <p className="text-muted-foreground tabular-nums">
          {requirement.passCount} of {requirement.totalMapCount} eligible maps
          passed
        </p>
      )}
      {isEarned && requirement.type === RequirementType.XpThreshold && (
        <p className="text-muted-foreground">
          {requirement.requiredXp.toLocaleString("en")} XP required
        </p>
      )}
      {unsatisfiedPrerequisiteGroups.length > 0 && (
        <ul aria-label="Unmet prerequisites" className="space-y-2">
          {unsatisfiedPrerequisiteGroups.map((group, index) => (
            <Prerequisite key={index} group={group} />
          ))}
        </ul>
      )}
    </div>
  )
}
