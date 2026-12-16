import type { RankedMap, RankedScore } from "@/client"
import { Badge } from "@/components/Badge"
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip"
import { formatPoints, formatScore } from "@/features/maps/utils"
import { cn } from "@/lib/utils"
import { getModifierByLong } from "@/utils/modifiers"
import { getAccuracy } from "@/utils/score"
import { formatTime } from "@/utils/time"
import { Pause, X } from "lucide-react"

interface Props {
  rankedMap: RankedMap
  rankedScore: RankedScore
  pointName: string
}

export const MapLeaderboardScore = ({ rankedMap, rankedScore, pointName }: Props) => {
  const { baseScore, modifiers, isFullCombo, missedNotes, badCuts, pauseStatistics } = rankedScore.score

  const rawPoints = "rawPoints" in rankedScore ? rankedScore.rawPoints : undefined
  const accuracy = getAccuracy(rankedMap, rankedScore)
  const missCount = Number(missedNotes) + Number(badCuts)

  return (
    <div className="col-span-full mt-1 grid grid-cols-2 gap-2 md:col-span-2 md:mt-0">
      {rawPoints ? (
        <Badge className="justify-center border-amber-800 bg-amber-800/10 text-amber-900 tabular-nums dark:border-amber-400 dark:bg-amber-400/20 dark:text-amber-400">
          {formatPoints(rawPoints)} {pointName}
        </Badge>
      ) : (
        <span className="text-muted-foreground text-center text-xs italic">{rankedScore.type.toLowerCase()}</span>
      )}

      <Badge className="justify-center border-blue-800 bg-blue-800/10 text-blue-900 tabular-nums dark:border-blue-400 dark:bg-blue-400/20 dark:text-blue-400">
        {accuracy.toFixed(2)}%
      </Badge>

      <Badge className="justify-center gap-1 tabular-nums">
        {formatScore(baseScore)}

        {modifiers && modifiers.toLowerCase() !== "none" && (
          <span className="text-muted-foreground self-end text-xs">
            {modifiers
              .split(",")
              .map((modifier) => getModifierByLong(modifier.trim()))
              .join(", ")}
          </span>
        )}
      </Badge>

      <div className="flex gap-2 sm:gap-3">
        {Boolean(pauseStatistics?.pauseCount) && (
          <Tooltip>
            <TooltipTrigger asChild>
              <Badge className="flex-1 justify-center border-red-800 bg-red-800/10 text-red-900 tabular-nums sm:hidden dark:border-red-400 dark:bg-red-400/20 dark:text-red-400">
                {formatTime(Number(pauseStatistics?.totalPauseDuration))}
                <Pause className="ml-1 size-3" />
              </Badge>
            </TooltipTrigger>
            <TooltipContent>{pauseStatistics?.pauseCount} pause</TooltipContent>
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
