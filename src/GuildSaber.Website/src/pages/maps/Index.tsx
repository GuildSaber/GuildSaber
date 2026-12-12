import { getRankedMap } from "@/client"
import { getRankedMapQueryKey } from "@/client/@tanstack/react-query.gen"
import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import { useSession } from "@/features/auth/hooks/useSession"
import MapAchievements from "@/features/maps/components/MapAchievements"
import MapHeader from "@/features/maps/components/MapHeader"
import MapLeaderboard from "@/features/maps/components/MapLeaderboard"
import { MapContextProvider } from "@/features/maps/contexts/mapContext"
import { useQuery } from "@tanstack/react-query"
import { SearchX } from "lucide-react"
import { useParams } from "react-router"

const MapsPage = () => {
  const { mapId } = useParams()
  const { data: session, isPending: loadingSession } = useSession()
  const path = { rankedMapId: mapId ?? "" }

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

  return (
    <MapContextProvider map={map}>
      <main className="space-y-3">
        <MapHeader />
        <MapAchievements />
        <Separator className="my-6 h-0.5!" />
        <MapLeaderboard />
      </main>
    </MapContextProvider>
  )
}

export default MapsPage
