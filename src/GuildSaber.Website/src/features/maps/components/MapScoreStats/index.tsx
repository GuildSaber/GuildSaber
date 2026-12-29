import type { UseQueryResult } from "@tanstack/react-query"
import { AlertCircle } from "lucide-react"
import type { Score, ScoreStatistics } from "@/client"
import { MapScoreStatsBadgeStats } from "@/features/maps/components/MapScoreStats/MapScoreStatsBadgeStats"
import { MapScoreStatsGraphScore } from "@/features/maps/components/MapScoreStats/MapScoreStatsGraphScore"
import { MapScoreStatsHandStats } from "@/features/maps/components/MapScoreStats/MapScoreStatsHandStats"

interface Props {
  statistics: UseQueryResult<ScoreStatistics, unknown>
  maxCombo: Score["maxCombo"]
  accuracy: string
}

const MapScoreStats = ({ statistics, maxCombo, accuracy }: Props) => {
  const { data, isEnabled, isPending, isError } = statistics

  if (!isEnabled || isPending) {
    return null
  }

  if (isError) {
    return (
      <div className="col-span-full flex items-center justify-center gap-1.5 px-3 py-2 text-xs text-muted-foreground">
        <AlertCircle className="size-3.5" />
        Failed to load statistics.
      </div>
    )
  }

  return (
    <div className="col-span-full grid min-w-0 grid-cols-1 gap-3 border-t pt-3 sm:gap-4 sm:p-3 lg:grid-cols-2">
      <div className="@container flex min-w-0 flex-col items-center gap-3">
        <MapScoreStatsHandStats accuracyTracker={data.accuracyTracker} />
        <MapScoreStatsBadgeStats
          winTracker={data.winTracker}
          hitTracker={data.hitTracker}
          maxCombo={maxCombo}
          accuracy={accuracy}
        />
      </div>

      <MapScoreStatsGraphScore data={data} />
    </div>
  )
}

export default MapScoreStats
