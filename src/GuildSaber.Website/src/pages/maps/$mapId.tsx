import { useQuery } from "@tanstack/react-query"
import { createFileRoute } from "@tanstack/react-router"
import { isString } from "remeda"
import ErrorState, { ResourceError } from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import { useSession } from "@/features/auth/hooks/useSession"
import { guildOptions } from "@/features/guilds/queries/guild"
import MapAchievements from "@/features/maps/components/MapAchievements"
import MapHeader from "@/features/maps/components/MapHeader"
import { MapHeaderSkeleton } from "@/features/maps/components/MapHeader/MapHeaderSkeleton"
import MapLeaderboard from "@/features/maps/components/MapLeaderboard"
import { RankedScoreSkeleton } from "@/features/maps/components/RankedScoreList/RankedScoreSkeleton"
import { rankedMapOptions } from "@/features/maps/queries/rankedMap"

const MapPage = () => {
  const { mapId } = Route.useParams()
  const session = useSession()
  const {
    data: map,
    isLoading,
    error,
    refetch,
  } = useQuery({
    ...rankedMapOptions(mapId, session.data),
    enabled: !session.isPending,
  })
  const guild = useQuery(guildOptions(map?.guildId))

  if (session.isPending || isLoading) {
    return <MapSkeleton />
  }

  if (!map) {
    return <ResourceError resource="map" error={error} retry={refetch} />
  }

  return (
    <main className="space-y-3">
      <MapHeader map={map} />
      <MapAchievements map={map} />
      <Separator className="my-6 h-0.5!" />
      {guild.isError ? (
        <ErrorState
          title="Could not load leaderboard"
          description="The guild’s ranking settings could not be loaded."
          actions={[
            { label: "Try again", onClick: () => void guild.refetch() },
          ]}
        />
      ) : (
        <MapLeaderboard map={map} guild={guild.data} />
      )}
    </main>
  )
}

const MapSkeleton = () => (
  <div role="status" aria-label="Loading map" className="space-y-3">
    <MapHeaderSkeleton />
    <Separator className="my-6 h-0.5!" />
    <div className="leading-none font-semibold">Leaderboard</div>
    <RankedScoreSkeleton />
  </div>
)

export const Route = createFileRoute("/maps/$mapId")({
  validateSearch: ({ point }): { point?: string } =>
    isString(point) ? { point } : {},
  component: MapPage,
  pendingComponent: MapSkeleton,
})
