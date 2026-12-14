import { getRankedMap } from "@/client"
import { getGuildExtendedOptions, getRankedMapQueryKey } from "@/client/@tanstack/react-query.gen"
import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import { useSession } from "@/features/auth/hooks/useSession"
import { contextPath, defaultContextId } from "@/features/guilds/hooks/useGuildRoute"
import MapAchievements from "@/features/maps/components/MapAchievements"
import MapHeader from "@/features/maps/components/MapHeader"
import MapLeaderboard from "@/features/maps/components/MapLeaderboard"
import { MapContextProvider } from "@/features/maps/contexts/mapContext"
import { useQuery } from "@tanstack/react-query"
import { SearchX } from "lucide-react"
import { Navigate, useLocation, useParams } from "react-router"

const MapsPage = () => {
  const { mapId } = useParams()
  const { data: session, isPending: loadingSession } = useSession()
  const path = { rankedMapId: mapId ?? "" }
  const { pathname, search } = useLocation()

  // The map includes hidden achievements earned by this viewer. Its guild is unknown until it loads.
  const { data: map, isLoading } = useQuery({
    queryKey: [
      ...getRankedMapQueryKey({ path }),
      session?.player.id,
      session?.members.map((m) => [m.guildId, m.editedAt]),
    ],
    queryFn: async ({ signal }) => (await getRankedMap({ path, signal, throwOnError: true })).data,
    enabled: Boolean(mapId) && !loadingSession,
    placeholderData: undefined,
    gcTime: 0,
  })

  const { data: guild, isError: guildError } = useQuery({
    ...getGuildExtendedOptions({ path: { guildId: String(map?.guildId ?? "") } }),
    enabled: Boolean(map),
    placeholderData: undefined,
  })

  const listPath = map && guild && contextPath(map.guildId, map.contextId, defaultContextId(guild.contexts))
  const canonicalPath = listPath && `${listPath}/maps/${map.id}`

  if (!map && !isLoading && !loadingSession) {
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
        {guildError ? (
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
