import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import { contextPath, defaultContextId } from "@/features/guilds/hooks/useGuildRoute"
import MapAchievements from "@/features/maps/components/MapAchievements"
import MapHeader from "@/features/maps/components/MapHeader"
import MapLeaderboard from "@/features/maps/components/MapLeaderboard"
import { MapContextProvider } from "@/features/maps/contexts/mapContext"
import { useRankedMap } from "@/features/maps/hooks/useRankedMap"
import { SearchX } from "lucide-react"
import { Navigate, useLocation, useParams } from "react-router"

const MapsPage = () => {
  const { mapId } = useParams()
  const { pathname, search } = useLocation()
  const { map, guild, isLoading, isGuildError } = useRankedMap(mapId)

  const listPath = map && guild && contextPath(map.guildId, map.contextId, defaultContextId(guild.contexts))
  const canonicalPath = listPath && `${listPath}/maps/${map.id}`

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

  if (canonicalPath && pathname !== canonicalPath) {
    return <Navigate replace to={`${canonicalPath}${search}`} />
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

export default MapsPage
