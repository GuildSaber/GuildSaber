import { useMediaQuery } from "usehooks-ts"
import type { AccuracyTracker } from "@/client"
import { Badge } from "@/components/Badge"
import { GaugeChart } from "@/components/CircleGaugeChart"
import {
  handStatistics,
  type Hand,
} from "@/features/maps/utils/scoreStatistics"
import { cn } from "@/lib/utils"

const GAUGE_SIZE = 80
const GAUGE_SIZE_MD = 88

const RED = "text-red-600 dark:text-red-400"
const BLUE = "text-blue-600 dark:text-blue-400"

interface Props {
  accuracyTracker: AccuracyTracker
}

export const MapScoreStatsHandStats = ({ accuracyTracker }: Props) => (
  <div className="flex flex-wrap items-start justify-center gap-6">
    <AccuracyRing tracker={accuracyTracker} hand="left" />
    <AccuracyRing tracker={accuracyTracker} hand="right" />
  </div>
)

const AccuracyRing = ({
  tracker,
  hand,
}: {
  tracker: AccuracyTracker
  hand: Hand
}) => {
  const data = handStatistics(tracker, hand)
  const isLeft = hand === "left"
  const label = isLeft ? "Left hand" : "Right hand"
  const isMdUp = useMediaQuery("(min-width: 768px)")

  if (!data) {
    return (
      <p className="self-center text-xs text-muted-foreground">
        {label} statistics unavailable.
      </p>
    )
  }

  const colorClass = isLeft ? RED : BLUE
  const pills = [
    { label: "TD", value: data.timeDependence.toFixed(3) },
    { label: "PRE", value: `${(data.preSwing * 100).toFixed(2)}%` },
    { label: "POST", value: `${(data.postSwing * 100).toFixed(2)}%` },
  ]

  return (
    <div className="flex flex-col items-center gap-1.5">
      <span className="flex h-4 items-center text-[11px] font-medium tracking-wide text-muted-foreground uppercase">
        {label}
      </span>

      <div
        className={cn("flex items-center gap-3", !isLeft && "flex-row-reverse")}
      >
        <div className="hidden flex-col gap-1 sm:flex">
          {pills.map((pill) => (
            <Badge
              key={pill.label}
              className={cn(
                "justify-between gap-1.5 border-current/30 bg-current/10 text-xs font-medium tabular-nums",
                colorClass,
              )}
            >
              <span className="opacity-70">{pill.label}</span>
              {pill.value}
            </Badge>
          ))}
        </div>

        <div
          className={cn(
            "flex items-center gap-2",
            !isLeft && "flex-row-reverse",
          )}
        >
          <div
            className={cn(
              "flex flex-col items-center gap-0.5 text-sm tabular-nums",
              colorClass,
            )}
          >
            {data.grid.map((part) => (
              <span key={part.name}>{part.value.toFixed(2)}</span>
            ))}
          </div>

          <div
            className={cn(
              "flex size-20 shrink-0 items-center justify-center md:size-22",
              colorClass,
            )}
          >
            <GaugeChart
              color="currentColor"
              data={data.grid}
              mirror={!isLeft}
              size={isMdUp ? GAUGE_SIZE_MD : GAUGE_SIZE}
              ringWidth={8}
              centerValue={data.value}
              valueClassName="text-base font-semibold tabular-nums"
            />
          </div>
        </div>
      </div>

      <div className="flex w-full flex-col gap-1 sm:hidden">
        {pills.map((pill) => (
          <Badge
            key={pill.label}
            className={cn(
              "w-full justify-between gap-1.5 border-current/30 bg-current/10 text-xs font-medium tabular-nums",
              colorClass,
            )}
          >
            <span className="opacity-70">{pill.label}</span>
            {pill.value}
          </Badge>
        ))}
      </div>
    </div>
  )
}
