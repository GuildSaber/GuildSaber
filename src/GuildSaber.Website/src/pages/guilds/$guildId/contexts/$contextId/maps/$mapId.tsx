import MapDetails from "@/features/maps/components/MapDetails"
import { validateMapSearch } from "@/features/maps/utils/leaderboardPoints"
import { createFileRoute } from "@tanstack/react-router"

export const Route = createFileRoute("/guilds/$guildId/contexts/$contextId/maps/$mapId")({
  validateSearch: validateMapSearch,
  component: MapDetails,
})
