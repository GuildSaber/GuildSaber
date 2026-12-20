import { AlertCircle, Logs } from "lucide-react"
import type { GuildExtended } from "@/client"
import ErrorState from "@/components/ErrorState"
import Pagination from "@/components/Pagination"
import MapLeaderboardFilters from "@/features/maps/components/MapLeaderboard/MapLeaderboardFilters"
import { MapLeaderboardRow } from "@/features/maps/components/MapLeaderboard/MapLeaderboardRow"
import { MapLeaderboardSkeleton } from "@/features/maps/components/MapLeaderboard/MapLeaderboardSkeleton"
import { useMapLeaderboard } from "@/features/maps/hooks/useMapLeaderboard"

interface Props {
  guild?: GuildExtended
}

const MapLeaderboard = ({ guild }: Props) => {
  const {
    contextPoints,
    activePoint,
    leaderboard,
    isLoading,
    isFetching,
    isError,
  } = useMapLeaderboard(guild)

  const hasScores = Boolean(leaderboard?.data?.length)

  return (
    <div>
      <div className="mb-3 flex flex-row flex-wrap justify-between gap-2">
        <div>
          <div className="leading-none font-semibold">Leaderboard</div>
          {leaderboard?.totalCount !== undefined && (
            <div className="text-sm text-muted-foreground">
              {String(leaderboard.totalCount)} scores
            </div>
          )}
        </div>

        {activePoint && (
          <MapLeaderboardFilters
            contextPoints={contextPoints}
            activePoint={activePoint}
          />
        )}
      </div>

      {isLoading && <MapLeaderboardSkeleton />}

      {isError && (
        <ErrorState
          title="Could not load scores"
          description="Please try again in a moment."
        />
      )}

      {!isLoading && !activePoint && (
        <div className="flex flex-col items-center gap-2 py-10 text-muted-foreground">
          <AlertCircle className="size-8 opacity-40" />
          <p className="text-sm font-medium">No ranking available</p>
          <p className="text-xs opacity-60">
            This context has no point categories yet.
          </p>
        </div>
      )}

      {leaderboard && !hasScores && (
        <div className="flex flex-col items-center gap-2 py-10 text-muted-foreground">
          <Logs className="size-8 opacity-40" />
          <p className="text-sm font-medium">No scores recorded</p>
          <p className="text-xs opacity-60">
            Be the first to set a score on this map!
          </p>
        </div>
      )}

      {hasScores && (
        <div className="flex flex-col gap-3 md:grid md:grid-cols-[auto_minmax(0,1fr)_auto_auto_auto_auto] md:items-start md:gap-x-3 md:gap-y-3">
          {leaderboard?.data?.map((score) => (
            <MapLeaderboardRow
              key={score.rankedScore.id}
              score={score}
              pointName={activePoint?.name ?? "pts"}
            />
          ))}
        </div>
      )}

      <Pagination
        totalPages={Number(leaderboard?.totalPages ?? 1)}
        isLoading={isFetching}
      />
    </div>
  )
}

export default MapLeaderboard
