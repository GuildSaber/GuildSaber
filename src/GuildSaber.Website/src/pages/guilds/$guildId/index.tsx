import GuildOverview from "@/features/guilds/components/GuildOverview"
import { createFileRoute } from "@tanstack/react-router"

export const Route = createFileRoute("/guilds/$guildId/")({ component: GuildOverview })
