import { ChevronDown, Loader2, Pause, Play } from "lucide-react"
import { lazy, Suspense, useState } from "react"
import { useMediaQuery } from "usehooks-ts"
import type { RankedScoreWithPlayer } from "@/client"
import Flag from "@/components/Flag"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { MapLeaderboardScore } from "@/features/maps/components/MapLeaderboard/MapLeaderboardScore"
import { useMapContext } from "@/features/maps/contexts/mapContext"
import { useMapScoreStats } from "@/features/maps/hooks/useMapScoreStats"
import { useReplayStore } from "@/features/maps/stores/replayStore"
import { LEADERBOARD } from "@/features/maps/utils/constants"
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
  score: RankedScoreWithPlayer
  pointName: string
}

export const MapLeaderboardRow = ({
  score: { rankedScore, player },
  pointName,
}: Props) => {
  const rankedMap = useMapContext()
  const { openReplay } = useReplayStore()
  const isMobile = useMediaQuery("(max-width: 639px)")
  const [isDetailsOpen, setIsDetailsOpen] = useState(false)

  const { score } = rankedScore
  const rank = "rank" in rankedScore ? Number(rankedScore.rank) : 0
  const hasReplay =
    score.type === LEADERBOARD.BeatLeader && Boolean(score.beatLeaderScoreId)
  const showStatistics = score.hasStatistics && isDetailsOpen

  const statistics = useMapScoreStats({
    scoreId: score.id,
    enabled: showStatistics,
  })

  const handleReplay = () => openReplay(score)
  const toggleDetails = () => setIsDetailsOpen((prev) => !prev)

  if (!rankedMap) {
    return null
  }

  const accuracy = formatAccuracy(rankedMap, rankedScore)

  return (
    <Card className="py-3 md:col-span-full md:grid md:grid-cols-subgrid md:gap-x-3">
      <CardContent className="grid grid-cols-[auto_minmax(0,1fr)] items-center gap-x-3 gap-y-2 px-3 md:col-span-full md:grid-cols-subgrid">
        <span
          className={cn(
            "text-center text-sm font-semibold tabular-nums",
            rank > 0 ? RANK_COLORS[rank] : "text-muted-foreground",
          )}
        >
          {rank > 0 ? `#${rank}` : "–"}
        </span>

        <div className="flex min-w-0 items-center gap-2 md:contents">
          <div className="flex min-w-0 flex-1 items-center gap-2">
            <Image
              src={player.playerInfo.avatarUrl}
              className="size-6 shrink-0 rounded-lg object-cover md:size-8"
            />
            <Flag
              code={player.playerInfo.country}
              className="h-3.5 w-5 shrink-0 object-cover"
            />
            <span className="truncate font-medium">
              {player.playerInfo.username}
            </span>
          </div>

          <div className="flex items-center justify-end gap-3 text-right md:flex-col-reverse md:items-end md:gap-1">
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

            <span className="shrink-0 text-right text-sm text-muted-foreground tabular-nums">
              {formatDate(score.setAt, isMobile ? "short" : "long")}
            </span>
          </div>

          <div className="flex items-center justify-end gap-3 md:flex-col-reverse">
            {score.hasStatistics && (
              <Button
                size="xs"
                variant="ghost"
                onClick={toggleDetails}
                aria-expanded={isDetailsOpen}
                aria-label={
                  isDetailsOpen
                    ? "Hide score statistics"
                    : "Show score statistics"
                }
              >
                {isDetailsOpen && statistics.isLoading ? (
                  <Loader2 className="animate-spin" />
                ) : (
                  <ChevronDown
                    className={cn(
                      "transition-transform",
                      isDetailsOpen && "rotate-180",
                    )}
                  />
                )}
              </Button>
            )}

            {hasReplay && (
              <Button
                size="xs"
                variant="outline"
                onClick={handleReplay}
                aria-label="Watch replay"
              >
                <Play className="size-3" />
              </Button>
            )}
          </div>
        </div>

        <MapLeaderboardScore
          accuracy={accuracy}
          rankedScore={rankedScore}
          pointName={pointName}
        />

        {showStatistics && (
          <Suspense
            fallback={
              <div
                className="col-span-full text-center text-xs text-muted-foreground"
                role="status"
              >
                Loading score statistics…
              </div>
            }
          >
            <MapScoreStats
              statistics={statistics}
              maxCombo={score.maxCombo}
              accuracy={accuracy}
            />
          </Suspense>
        )}
      </CardContent>
    </Card>
  )
}
