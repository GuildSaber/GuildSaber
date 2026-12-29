import { useQuery } from "@tanstack/react-query"
import { AlertCircle, Logs } from "lucide-react"
import { isDefined } from "remeda"
import type { GuildExtended, RankedMap } from "@/client"
import { defaultContextId } from "@/features/guilds/utils/navigation"
import MapLeaderboardFilters from "@/features/maps/components/MapLeaderboard/MapLeaderboardFilters"
import { MapLeaderboardRow } from "@/features/maps/components/MapLeaderboard/MapLeaderboardRow"
import RankedScoreList from "@/features/maps/components/RankedScoreList"
import { useMapLeaderboardFilters } from "@/features/maps/hooks/useMapLeaderboardFilters"
import { mapLeaderboardOptions } from "@/features/maps/queries/leaderboard"
import { leaderboardPoints } from "@/features/maps/utils/leaderboardPoints"

interface Props {
  map: RankedMap
  guild?: GuildExtended
}

const MapLeaderboard = ({ map, guild }: Props) => {
  const [filters] = useMapLeaderboardFilters()

  const { contextPoints, activePoint } = leaderboardPoints(
    guild,
    map.contextId,
    filters.point,
  )

  const {
    data: leaderboard,
    isLoading,
    isFetching,
    isError,
  } = useQuery(mapLeaderboardOptions(map, activePoint, filters))

  const defaultId = defaultContextId(guild?.contexts)
  const totalCount = leaderboard?.totalCount

  return (
    <div className="max-lg:pb-16">
      <div className="mb-3 flex flex-row flex-wrap justify-between gap-2">
        <div>
          <div className="leading-none font-semibold">Leaderboard</div>
          {isDefined(totalCount) && (
            <div className="text-sm text-muted-foreground">
              {String(totalCount)} scores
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

      <RankedScoreList
        totalPages={leaderboard?.totalPages}
        isLoading={!guild || isLoading}
        isFetching={isFetching}
        isError={isError}
        empty={<EmptyLeaderboard hasPoint={Boolean(activePoint)} />}
      >
        {leaderboard?.data?.map((score) => (
          <MapLeaderboardRow
            rankedMap={map}
            key={score.rankedScore.id}
            score={score}
            pointName={activePoint?.name ?? "pts"}
            defaultId={defaultId}
          />
        ))}
      </RankedScoreList>
    </div>
  )
}

const EmptyLeaderboard = ({ hasPoint }: { hasPoint: boolean }) => {
  const Icon = hasPoint ? Logs : AlertCircle

  return (
    <div className="flex flex-col items-center gap-2 py-10 text-muted-foreground">
      <Icon className="size-8 opacity-40" />
      <p className="text-sm font-medium">
        {hasPoint ? "No scores recorded" : "No ranking available"}
      </p>
      <p className="text-xs opacity-60">
        {hasPoint
          ? "Be the first to set a score on this map!"
          : "This context has no point categories yet."}
      </p>
    </div>
  )
}

export default MapLeaderboard
