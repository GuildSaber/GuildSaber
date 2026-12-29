import type { ReactNode } from "react"
import { isDefined } from "remeda"
import type { HitTracker, Score, WinTracker } from "@/client"
import { Badge } from "@/components/Badge"
import { statNumber } from "@/features/maps/utils/scoreStatistics"
import { cn } from "@/lib/utils"
import { formatTime } from "@/utils/time"

const RED = "text-red-600 dark:text-red-400"
const BLUE = "text-blue-600 dark:text-blue-400"

interface Props {
  winTracker: WinTracker
  hitTracker: HitTracker
  maxCombo: Score["maxCombo"]
  accuracy: string
}

export const MapScoreStatsBadgeStats = ({
  winTracker,
  hitTracker,
  maxCombo,
  accuracy,
}: Props) => {
  const { pauseStatistics } = winTracker
  const jumpDistance = statNumber(winTracker.jumpDistance)
  const max115Streak = statNumber(hitTracker.max115Streak)

  const totals = {
    leftMistakes: Number(hitTracker.leftMiss) + Number(hitTracker.leftBadCuts),
    rightMistakes:
      Number(hitTracker.rightMiss) + Number(hitTracker.rightBadCuts),
    missedNotes: Number(hitTracker.leftMiss) + Number(hitTracker.rightMiss),
    badCuts: Number(hitTracker.leftBadCuts) + Number(hitTracker.rightBadCuts),
    bombs: Number(hitTracker.leftBombs) + Number(hitTracker.rightBombs),
  }

  return (
    <div className="grid w-full grid-cols-2 gap-1.5 @sm:flex @sm:flex-wrap @sm:justify-center">
      <StatPill
        stat={{
          label: "Total mistakes",
          value: totals.leftMistakes + totals.rightMistakes,
          parts: [
            { value: totals.leftMistakes, colorClass: RED },
            { value: totals.rightMistakes, colorClass: BLUE },
          ],
        }}
      />

      <StatPill stat={{ label: "Missed notes", value: totals.missedNotes }} />

      <StatPill
        stat={{
          label: "Bad cuts",
          value: totals.badCuts,
          parts: [
            { value: hitTracker.leftBadCuts, colorClass: RED },
            { value: hitTracker.rightBadCuts, colorClass: BLUE },
          ],
        }}
      />

      <StatPill stat={{ label: "Bomb hit", value: totals.bombs }} />
      <StatPill stat={{ label: "Max combo", value: maxCombo ?? "–" }} />

      {Number.isFinite(max115Streak) && (
        <StatPill stat={{ label: "115 streak", value: max115Streak }} />
      )}

      {pauseStatistics && (
        <StatPill
          stat={{ label: "Pauses", value: pauseStatistics.pauseCount }}
        />
      )}

      {pauseStatistics && Number(pauseStatistics.pauseCount) > 0 && (
        <StatPill
          stat={{
            label: "Pause time",
            value: formatTime(
              Number(pauseStatistics.totalPauseDuration),
              "milliseconds",
            ),
          }}
        />
      )}

      <StatPill stat={{ label: "Accuracy", value: accuracy }} />

      {Number.isFinite(jumpDistance) && (
        <StatPill stat={{ label: "JD", value: jumpDistance.toFixed(2) }} />
      )}
    </div>
  )
}

interface StatPillPart {
  value: ReactNode
  colorClass: string
}

interface StatPillData {
  label: string
  value?: ReactNode
  parts?: StatPillPart[]
}

const StatPill = ({ stat }: { stat: StatPillData }) => (
  <Badge className="min-w-0 flex-wrap gap-1 first:col-span-full last:even:col-span-full @max-sm:text-xs @sm:gap-1.5">
    <span className="font-medium text-muted-foreground @max-sm:mr-auto">
      {stat.label}
    </span>
    {isDefined(stat.value) && (
      <span className="tabular-nums">{stat.value}</span>
    )}

    {stat.parts?.map((part, index) => (
      <span
        key={index}
        className={cn(
          "flex items-center justify-center rounded-xs bg-current/10 px-1 text-xs font-semibold tabular-nums",
          part.colorClass,
        )}
      >
        {part.value}
      </span>
    ))}
  </Badge>
)
