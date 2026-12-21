import { AlertCircle } from "lucide-react"
import type { Score } from "@/client"
import type { useMapScoreStats } from "@/features/maps/hooks/useMapScoreStats"
import { MapScoreStatsBadgeStats } from "@/features/maps/components/MapScoreStats/MapScoreStatsBadgeStats"
import { MapScoreStatsGraphScore } from "@/features/maps/components/MapScoreStats/MapScoreStatsGraphScore"
import { MapScoreStatsHandStats } from "@/features/maps/components/MapScoreStats/MapScoreStatsHandStats"

interface Props {
  statistics: ReturnType<typeof useMapScoreStats>
  maxCombo: Score["maxCombo"]
  accuracy: string
}

const MapScoreStats = ({ statistics, maxCombo, accuracy }: Props) => {
  const { data, isPending, isError } = statistics

  if (isPending) {
    return null
  }

  if (isError || !data) {
    return (
      <div className="col-span-full flex items-center justify-center gap-1.5 px-3 py-2 text-xs text-muted-foreground">
        <AlertCircle className="size-3.5" />
        Failed to load statistics.
      </div>
    )
  }

  return (
    <div className="col-span-full grid grid-cols-1 gap-4 p-3 lg:grid-cols-2">
      <div className="flex flex-col items-center gap-3">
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
