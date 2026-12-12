import type { RankedScoreWithPlayer } from "@/client"
import { Badge } from "@/components/Badge"
import Flag from "@/components/Flag"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip"
import { useMapContext } from "@/features/maps/contexts/mapContext"
import { useMapScoreStats } from "@/features/maps/hooks/useMapScoreStats"
import { useReplayStore } from "@/features/maps/stores/replayStore"
import { formatDate, formatPoints, formatScore } from "@/features/maps/utils"
import { cn } from "@/lib/utils"
import { LEADERBOARD } from "@/utils/constants"
import { getModifierByLong } from "@/utils/modifiers"
import { getAccuracy } from "@/utils/score"
import { formatTime } from "@/utils/time"
import { ChevronDown, Loader2, Pause, Play, X } from "lucide-react"
import { lazy, Suspense, useState } from "react"
import { useMediaQuery } from "usehooks-ts"

const MapScoreStats = lazy(() => import("@/features/maps/components/MapScoreStats"))

const RANK_COLORS: Record<number, string> = {
  1: "text-amber-400",
  2: "text-slate-400",
  3: "text-orange-600",
}

interface Props {
  score: RankedScoreWithPlayer
  pointName: string
}

export const MapLeaderboardRow = ({ score, pointName }: Props) => {
  const { rankedScore, player } = score
  const { openReplay } = useReplayStore()
  const rankedMap = useMapContext()

  const { rank } = rankedScore as { rank: number | undefined }
  const { rawPoints } = rankedScore as { rawPoints: number | undefined }

  const isMobile = useMediaQuery("(max-width: 639px)")
  const beatLeaderScore = rankedScore.score.type === LEADERBOARD.BeatLeader ? rankedScore.score : undefined

  const hasReplay = Boolean(beatLeaderScore?.beatLeaderScoreId)
  const pauseCount = rankedScore.score.pauseStatistics?.pauseCount
  const hasPause = Boolean(pauseCount)
  const totalPauseDuration = rankedScore.score.pauseStatistics?.totalPauseDuration
  const { hasStatistics, isFullCombo, missedNotes, badCuts } = rankedScore.score
  const missCount = Number(missedNotes) + Number(badCuts)

  const handleReplay = () => openReplay(rankedScore.score)

  const [isDetailsOpen, setIsDetailsOpen] = useState(false)
  const toggleDetails = () => setIsDetailsOpen((prev) => !prev)

  const statistics = useMapScoreStats({
    scoreId: Number(rankedScore.score.id),
    enabled: hasStatistics && isDetailsOpen,
  })

  if (!rankedMap) {
    return null
  }

  return (
    <Card className="py-3 md:col-span-full md:grid md:grid-cols-subgrid md:gap-x-3">
      <CardContent className="grid grid-cols-[auto_minmax(0,1fr)] items-center gap-x-3 gap-y-2 px-3 md:col-span-full md:grid-cols-subgrid">
        <span
          className={cn(
            "text-center text-sm font-semibold tabular-nums",
            rank !== null ? RANK_COLORS[Number(rank)] : "text-muted-foreground",
          )}
        >
          {rank ? `#${rank}` : "–"}
        </span>

        <div className="flex min-w-0 items-center gap-2 md:contents">
          <div className="flex min-w-0 flex-1 items-center gap-2">
            <Image src={player.playerInfo.avatarUrl} className="size-6 shrink-0 rounded-lg object-cover md:size-8" />
            <Flag code={player.playerInfo.country} className="h-3.5 w-5 shrink-0 object-cover" />
            <span className="truncate font-medium">{player.playerInfo.username}</span>
          </div>

          <div className="flex items-center justify-end gap-3 text-right md:flex-col-reverse md:items-end md:gap-1">
            {hasPause && (
              <Tooltip>
                <TooltipTrigger asChild>
                  <span className="hidden items-center justify-center text-right text-sm text-red-900 tabular-nums sm:flex dark:text-red-400">
                    {formatTime(Number(totalPauseDuration))}
                    <Pause className="ml-1 size-3" />
                  </span>
                </TooltipTrigger>
                <TooltipContent>{pauseCount ?? "–"} pauses</TooltipContent>
              </Tooltip>
            )}
            <span className="text-muted-foreground shrink-0 text-right text-sm tabular-nums">
              {formatDate(rankedScore.score.setAt, isMobile ? "short" : "long")}
            </span>
          </div>

          <div className="flex items-center justify-end gap-3 md:flex-col-reverse">
            {hasStatistics && (
              <Button
                size="xs"
                variant="ghost"
                onClick={toggleDetails}
                aria-expanded={isDetailsOpen}
                aria-label={isDetailsOpen ? "Hide score statistics" : "Show score statistics"}
              >
                {isDetailsOpen && statistics.isLoading ? (
                  <Loader2 className="animate-spin" />
                ) : (
                  <ChevronDown className={cn("transition-transform", isDetailsOpen && "rotate-180")} />
                )}
              </Button>
            )}

            {hasReplay && (
              <Button size="xs" variant="outline" onClick={handleReplay}>
                <Play className="size-3" />
              </Button>
            )}
          </div>
        </div>

        <div className="col-span-full mt-1 grid grid-cols-2 gap-2 md:col-span-2 md:mt-0">
          {rawPoints ? (
            <Badge className="justify-center border-amber-800 bg-amber-800/10 text-amber-900 tabular-nums dark:border-amber-400 dark:bg-amber-400/20 dark:text-amber-400">
              {formatPoints(rawPoints)} {pointName}
            </Badge>
          ) : (
            <span className="text-muted-foreground text-center text-xs italic">
              {rankedScore.type?.toLowerCase() ?? "–"}
            </span>
          )}

          <Badge className="justify-center border-blue-800 bg-blue-800/10 text-blue-900 tabular-nums dark:border-blue-400 dark:bg-blue-400/20 dark:text-blue-400">
            {`${getAccuracy(rankedMap, rankedScore).toFixed(2)}%`}
          </Badge>

          <Badge className="justify-center gap-1 tabular-nums">
            {formatScore(rankedScore.score.baseScore)}
            {rankedScore.score.modifiers && rankedScore.score.modifiers.toLowerCase() !== "none" && (
              <span className="text-muted-foreground self-end text-xs">
                {rankedScore.score.modifiers
                  .split(",")
                  .map((m) => getModifierByLong(m.trim()))
                  .join(", ")}
              </span>
            )}
          </Badge>

          <div className="flex gap-2 sm:gap-3">
            {hasPause && (
              <Tooltip>
                <TooltipTrigger asChild>
                  <Badge className="flex-1 justify-center border-red-800 bg-red-800/10 text-red-900 tabular-nums sm:hidden dark:border-red-400 dark:bg-red-400/20 dark:text-red-400">
                    {formatTime(Number(totalPauseDuration))}
                    <Pause className="ml-1 size-3" />
                  </Badge>
                </TooltipTrigger>
                <TooltipContent>{pauseCount ?? "–"} pause</TooltipContent>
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

        {isDetailsOpen && hasStatistics && (
          <Suspense
            fallback={
              <div className="text-muted-foreground col-span-full text-center text-xs" role="status">
                Loading score statistics…
              </div>
            }
          >
            <MapScoreStats statistics={statistics} maxCombo={rankedScore.score.maxCombo} />
          </Suspense>
        )}
      </CardContent>
    </Card>
  )
}
