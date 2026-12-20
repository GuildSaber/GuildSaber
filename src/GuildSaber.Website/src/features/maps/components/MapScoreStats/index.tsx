import type { Score } from "@/client"
import { MapScoreStatsBadgeStats } from "@/features/maps/components/MapScoreStats/MapScoreStatsBadgeStats"
import { MapScoreStatsGraphScore } from "@/features/maps/components/MapScoreStats/MapScoreStatsGraphScore"
import { MapScoreStatsHandStats } from "@/features/maps/components/MapScoreStats/MapScoreStatsHandStats"
import type { useMapScoreStats } from "@/features/maps/hooks/useMapScoreStats"
import { AlertCircle } from "lucide-react"

interface Props {
  statistics: ReturnType<typeof useMapScoreStats>
  maxCombo: Score["maxCombo"]
  accuracy: string
}

const MapScoreStats = ({ statistics, maxCombo, accuracy }: Props) => {
  const { data, isLoading, isError } = statistics

  if (isLoading) {
    return null
  }

  if (isError || !data) {
    return (
      <div className="bg-muted/40 text-muted-foreground col-span-full flex items-center justify-center gap-1.5 rounded-md px-3 py-2 text-xs">
        <AlertCircle className="size-3.5" />
        Failed to load statistics.
      </div>
    )
  }

  return (
    <div className="bg-muted/40 col-span-full flex flex-col gap-3 rounded-md p-3">
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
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
    </div>
  )
}

export default MapScoreStats
