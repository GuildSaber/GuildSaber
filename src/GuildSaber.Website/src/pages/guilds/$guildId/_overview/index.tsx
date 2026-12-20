import { createFileRoute } from "@tanstack/react-router"
import GuildMapsList from "@/features/guilds/components/GuildMaps/GuildMapsList"

export const Route = createFileRoute("/guilds/$guildId/_overview/")({
  component: GuildMapsList,
})
