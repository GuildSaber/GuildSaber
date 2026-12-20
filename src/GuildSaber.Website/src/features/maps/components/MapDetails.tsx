import { Navigate, useMatch, useRouter } from "@tanstack/react-router"
import { SearchX } from "lucide-react"
import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import { defaultContextId, mapLink } from "@/features/guilds/utils/navigation"
import MapAchievements from "@/features/maps/components/MapAchievements"
import MapHeader from "@/features/maps/components/MapHeader"
import MapLeaderboard from "@/features/maps/components/MapLeaderboard"
import { MapContextProvider } from "@/features/maps/contexts/mapContext"
import { useRankedMap } from "@/features/maps/hooks/useRankedMap"

const MapDetails = () => {
  // During a navigation the global location already points to the next page.
  const { pathname, mapId } = useMatch({
    strict: false,
    select: (match) => ({
      pathname: match.pathname,
      mapId: match.params.mapId,
    }),
  })
  const router = useRouter()
  const { map, guild, isLoading, isGuildError } = useRankedMap(mapId)

  if (!map && !isLoading) {
    return (
      <ErrorState
        icon={SearchX}
        title="Map not found"
        variant="warning"
        description="The map you're looking for doesn't exist or has been removed."
      />
    )
  }

  if (map && guild) {
    const canonical = mapLink(map, defaultContextId(guild.contexts))

    if (pathname !== router.buildLocation(canonical).pathname) {
      return <Navigate {...canonical} replace search hash />
    }
  }

  return (
    <MapContextProvider map={map}>
      <main className="space-y-3">
        <MapHeader />
        <MapAchievements />

        <Separator className="my-6 h-0.5!" />

        {isGuildError ? (
          <ErrorState
            title="Could not load leaderboard"
            description="The guild’s ranking settings could not be loaded."
          />
        ) : (
          <MapLeaderboard guild={guild} />
        )}
      </main>
    </MapContextProvider>
  )
}

export default MapDetails
