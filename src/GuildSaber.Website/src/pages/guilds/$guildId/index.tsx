import { createFileRoute } from "@tanstack/react-router"
import GuildOverview from "@/features/guilds/components/GuildOverview"

export const Route = createFileRoute("/guilds/$guildId/")({
  component: GuildOverview,
})
