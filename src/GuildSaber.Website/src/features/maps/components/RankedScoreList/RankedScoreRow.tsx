import { useQuery } from "@tanstack/react-query"
import { ChevronDown, Clock3, Loader2, Pause } from "lucide-react"
import {
  lazy,
  Suspense,
  useDeferredValue,
  useState,
  type ReactNode,
} from "react"
import type { RankedMap, RankedScore } from "@/client"
import { getScoreStatisticsOptions } from "@/client/@tanstack/react-query.gen"
import { Button } from "@/components/ui/button"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { RankedScoreBadges } from "@/features/maps/components/RankedScoreList/RankedScoreBadges"
import ReplayButton from "@/features/maps/components/ReplayButton"
import { formatAccuracy } from "@/features/maps/utils/score"
import { cn } from "@/lib/utils"
import { formatDate, formatTime } from "@/utils/time"

const MapScoreStats = lazy(
  () => import("@/features/maps/components/MapScoreStats"),
)

const RANK_COLORS: Record<number, string> = {
  1: "text-amber-400",
  2: "text-slate-400",
  3: "text-orange-600",
}

interface Props {
  rankedMap: RankedMap
  rankedScore: RankedScore
  pointName: string
  children: ReactNode
}

export const RankedScoreRow = ({
  rankedMap,
  rankedScore,
  pointName,
  children,
}: Props) => {
  const [isDetailsOpen, setIsDetailsOpen] = useState(false)

  const { score } = rankedScore
  const rank = "rank" in rankedScore ? Number(rankedScore.rank) : 0
  const accuracy = formatAccuracy(rankedMap, rankedScore)

  const showStatistics = isDetailsOpen && score.hasStatistics

  const statistics = useQuery({
    ...getScoreStatisticsOptions({ path: { scoreId: score.id } }),
    enabled: showStatistics,
  })

  const isPanelReady = useDeferredValue(showStatistics || statistics.isFetched)

  const isLoadingStatistics =
    showStatistics && (!isPanelReady || statistics.isPending)

  const toggleDetails = () => setIsDetailsOpen((prev) => !prev)

  return (
    <div className="grid grid-cols-[2rem_repeat(2,minmax(0,1fr))] gap-2 rounded-xl border bg-card p-3 text-card-foreground md:col-span-full md:grid-cols-subgrid md:items-center md:gap-x-3">
      <span
        className={cn(
          "self-center text-center text-sm font-semibold tabular-nums max-md:-mx-1",
          rank > 0 ? RANK_COLORS[rank] : "text-muted-foreground",
        )}
      >
        {rank > 0 ? `#${rank}` : "–"}
      </span>

      <div className="col-span-2 flex min-w-0 items-center justify-between gap-2 max-md:pr-5 md:contents">
        {children}

        <div className="flex shrink-0 items-center gap-3 md:flex-col-reverse md:items-end md:gap-1">
          {Number(score.pauseStatistics?.pauseCount ?? 0) > 0 && (
            <Tooltip>
              <TooltipTrigger asChild>
                <span className="hidden items-center justify-center text-right text-sm text-red-900 tabular-nums sm:flex dark:text-red-400">
                  {formatTime(
                    Number(score.pauseStatistics?.totalPauseDuration),
                    "milliseconds",
                  )}
                  <Pause className="ml-1 size-3" />
                </span>
              </TooltipTrigger>
              <TooltipContent>
                {score.pauseStatistics?.pauseCount} pauses
              </TooltipContent>
            </Tooltip>
          )}

          <time
            dateTime={score.setAt}
            className="flex items-center gap-1 text-xs text-muted-foreground tabular-nums md:text-sm"
          >
            <Clock3 aria-hidden className="size-3 sm:hidden" />
            <span aria-hidden className="sm:hidden">
              {formatDate(score.setAt)}
            </span>
            <span className="max-sm:sr-only">
              {formatDate(score.setAt, "long")}
            </span>
          </time>
        </div>
      </div>

      <div
        className={cn(
          "grid grid-cols-1 items-center *:transition-none",
          "max-md:row-span-2 max-md:grid-rows-subgrid max-md:*:size-8 max-md:*:rounded",
          "md:w-7.5 md:gap-2.5 md:pointer-coarse:grid-rows-2 md:pointer-coarse:gap-2 md:pointer-coarse:*:h-7.5",
          "pointer-coarse:*:relative pointer-coarse:*:after:absolute pointer-coarse:*:after:-inset-x-1.75 pointer-coarse:*:after:-inset-y-1.25",
        )}
      >
        <ReplayButton score={score} />

        {score.hasStatistics && (
          <Button
            size="xs"
            variant="ghost"
            className="row-start-2 border border-input aria-expanded:bg-secondary md:pointer-fine:row-auto md:pointer-fine:border-transparent"
            onClick={toggleDetails}
            aria-busy={isLoadingStatistics}
            aria-expanded={isDetailsOpen}
            aria-label={
              isDetailsOpen ? "Hide score statistics" : "Show score statistics"
            }
          >
            {isLoadingStatistics ? (
              <Loader2 className="animate-spin" />
            ) : (
              <ChevronDown
                className={isDetailsOpen ? "rotate-180" : undefined}
              />
            )}
          </Button>
        )}
      </div>

      <RankedScoreBadges
        accuracy={accuracy}
        rankedScore={rankedScore}
        pointName={pointName}
      />

      <Suspense fallback={null}>
        {isPanelReady && (
          <MapScoreStats
            statistics={statistics}
            maxCombo={score.maxCombo}
            accuracy={accuracy}
          />
        )}
      </Suspense>
    </div>
  )
}
