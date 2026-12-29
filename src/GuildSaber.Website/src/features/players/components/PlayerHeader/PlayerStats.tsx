import { useQuery } from "@tanstack/react-query"
import { CircleCheck, Trophy, Zap } from "lucide-react"
import { isNullish } from "remeda"
import type { TrophiesData } from "@/client"
import { Badge } from "@/components/Badge"
import { Skeleton } from "@/components/ui/skeleton"
import { formatPoints } from "@/features/maps/utils/score"
import { playerStatsOptions } from "@/features/players/queries/ranking"
import { cn } from "@/lib/utils"

const trophiesByTier = [
  { key: "ruby", label: "Ruby", color: "text-rose-500" },
  { key: "diamond", label: "Diamond", color: "text-cyan-500" },
  { key: "gold", label: "Gold", color: "text-amber-500" },
  { key: "silver", label: "Silver", color: "text-slate-400" },
  { key: "plastic", label: "Plastic", color: "text-orange-700" },
] as const

const isTotal = ({ categoryId }: { categoryId?: number | null }) =>
  isNullish(categoryId)

interface Props {
  contextId: number
  playerId: number
  trophies?: TrophiesData
}

const PlayerStats = ({ contextId, playerId, trophies }: Props) => {
  const {
    data: stats,
    isPending,
    error,
  } = useQuery(playerStatsOptions(playerId, contextId))

  const totals = stats?.simplePointsWithRank?.filter(isTotal)
  const passes = stats?.passCountsWithRank?.find(isTotal)
  const passCount = passes?.passCount ?? 0
  const earned = trophiesByTier.filter(({ key }) => Number(trophies?.[key]) > 0)

  return (
    <div className="flex flex-wrap items-center gap-1.5 tabular-nums empty:hidden max-sm:col-span-full sm:self-start">
      {isPending && <Skeleton className="h-7 w-full max-w-64" />}
      {error && (
        <p role="status" className="text-sm text-muted-foreground">
          {Number(error.status) === 404
            ? "No statistics in this context."
            : "Could not load statistics."}
        </p>
      )}

      {totals?.map(({ pointId, name, points, rank }) => (
        <Badge key={pointId} className="gap-2">
          {Number(rank) > 0 && (
            <span className="flex items-center gap-1 font-semibold text-amber-700 dark:text-amber-400">
              <Trophy aria-label="Rank" className="size-4" />#{rank}
            </span>
          )}
          <span>
            {formatPoints(points ?? 0)} {name}
          </span>
        </Badge>
      ))}

      {passes && (
        <Badge>
          <CircleCheck className="size-4 text-emerald-600 dark:text-emerald-400" />
          {passCount} {Number(passCount) === 1 ? "pass" : "passes"}
        </Badge>
      )}

      {typeof stats?.contextXp === "number" && (
        <Badge>
          <Zap className="size-4 text-violet-500" />
          {stats.contextXp.toLocaleString("en")} XP
        </Badge>
      )}

      {earned.length > 0 && (
        <Badge className="gap-2">
          {earned.map(({ key, label, color }) => (
            <span
              key={key}
              title={`${label} trophies`}
              className="flex items-center gap-1"
            >
              <Trophy
                aria-label={`${label} trophies`}
                className={cn("size-4", color)}
              />
              {trophies?.[key]}
            </span>
          ))}
        </Badge>
      )}
    </div>
  )
}

export default PlayerStats
