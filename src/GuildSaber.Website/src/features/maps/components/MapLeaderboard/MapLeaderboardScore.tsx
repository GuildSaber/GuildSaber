import { Info, Pause, X } from "lucide-react"
import type { RankedScore } from "@/client"
import { Badge } from "@/components/Badge"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { getModifierByLong } from "@/features/maps/utils/modifiers"
import {
  awardedPoints,
  formatPoints,
  formatScore,
} from "@/features/maps/utils/score"
import { cn } from "@/lib/utils"
import { formatTime } from "@/utils/time"

interface Props {
  accuracy: string
  rankedScore: RankedScore
  pointName: string
}

const invalidReasons: Record<string, string> = {
  MinAccuracyRequirements: "Below the required accuracy",
  ProhibitedModifiers: "Prohibited modifiers used",
  MissingModifiers: "Required modifiers missing",
  PausedTooMuch: "Pause limit exceeded",
  NoFullCombo: "Full combo required",
  MissingPauseStatistics: "Pause statistics missing",
  Unspecified: "No reason provided",
}

const ScoreResult = ({
  rankedScore,
  pointName,
}: Pick<Props, "rankedScore" | "pointName">) => {
  const points = awardedPoints(rankedScore)

  if (points !== undefined) {
    return (
      <Badge className="justify-center border-amber-800 bg-amber-800/10 text-amber-900 tabular-nums dark:border-amber-400 dark:bg-amber-400/20 dark:text-amber-400">
        {formatPoints(points)} {pointName}
      </Badge>
    )
  }

  if (rankedScore.type === "Invalid") {
    const reasons = rankedScore.invalidReason
      .split(",")
      .map((reason) => reason.trim())

    return (
      <Popover>
        <PopoverTrigger className="flex items-center justify-center gap-1 rounded border text-xs text-destructive hover:bg-muted">
          Invalid <Info aria-hidden className="size-3.5" />
        </PopoverTrigger>
        <PopoverContent className="w-fit max-w-64 text-sm">
          <ul className="list-disc pl-4">
            {reasons.map((reason) => (
              <li key={reason}>{invalidReasons[reason] ?? reason}</li>
            ))}
          </ul>
        </PopoverContent>
      </Popover>
    )
  }

  return (
    <Badge className="justify-center text-xs text-muted-foreground">
      {rankedScore.type}
    </Badge>
  )
}

export const MapLeaderboardScore = ({
  accuracy,
  rankedScore,
  pointName,
}: Props) => {
  const {
    baseScore,
    modifiers,
    isFullCombo,
    missedNotes,
    badCuts,
    pauseStatistics,
  } = rankedScore.score

  const missCount = Number(missedNotes) + Number(badCuts)

  return (
    <div className="col-span-full mt-1 grid grid-cols-2 gap-2 md:col-span-2 md:mt-0">
      <ScoreResult rankedScore={rankedScore} pointName={pointName} />

      <Badge className="justify-center border-blue-800 bg-blue-800/10 text-blue-900 tabular-nums dark:border-blue-400 dark:bg-blue-400/20 dark:text-blue-400">
        <span className="sr-only">Accuracy</span>
        {accuracy}
      </Badge>

      <Badge className="flex-wrap justify-center gap-x-1 gap-y-0 tabular-nums">
        <span className="sr-only">Effective score</span>
        {formatScore(rankedScore.effectiveScore)}

        {modifiers && modifiers.toLowerCase() !== "none" && (
          <span className="text-xs text-muted-foreground">
            {modifiers
              .split(",")
              .map((modifier) => getModifierByLong(modifier.trim()))
              .join(", ")}
          </span>
        )}
        {Number(rankedScore.effectiveScore) !== Number(baseScore) && (
          <span className="basis-full text-center text-xs text-muted-foreground">
            Base {formatScore(baseScore)}
          </span>
        )}
      </Badge>

      <div className="flex flex-wrap gap-2 sm:gap-3">
        {Number(pauseStatistics?.pauseCount ?? 0) > 0 && (
          <Tooltip>
            <TooltipTrigger asChild>
              <Badge className="flex-1 justify-center border-red-800 bg-red-800/10 text-red-900 tabular-nums sm:hidden dark:border-red-400 dark:bg-red-400/20 dark:text-red-400">
                {formatTime(
                  Number(pauseStatistics?.totalPauseDuration),
                  "milliseconds",
                )}
                <Pause className="ml-1 size-3" />
              </Badge>
            </TooltipTrigger>
            <TooltipContent>
              {pauseStatistics?.pauseCount} pauses
            </TooltipContent>
          </Tooltip>
        )}

        <Badge
          className={cn(
            "flex-1 justify-center tabular-nums",
            isFullCombo
              ? "border-green-800 bg-green-800/10 text-green-900 dark:border-green-400 dark:bg-green-400/20 dark:text-green-400"
              : "border-red-800 bg-red-800/10 text-red-900 dark:border-red-400 dark:bg-red-400/20 dark:text-red-400",
          )}
        >
          {isFullCombo ? (
            "FC"
          ) : (
            <>
              <X className="size-4" />
              {missCount}
            </>
          )}
        </Badge>
      </div>
    </div>
  )
}
