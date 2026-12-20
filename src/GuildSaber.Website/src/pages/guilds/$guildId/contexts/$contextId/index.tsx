import { createFileRoute, Navigate, useNavigate } from "@tanstack/react-router"
import { SearchX } from "lucide-react"
import ErrorState from "@/components/ErrorState"
import GuildOverview from "@/features/guilds/components/GuildOverview"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import {
  selectLastContext,
  useGuildsStore,
} from "@/features/guilds/stores/guildsStore"
import { guildLink } from "@/features/guilds/utils/navigation"

const GuildContextPage = () => {
  const { guildId, contextIdParam, defaultId, guild, context } = useGuildRoute()
  const lastContextId = useGuildsStore(selectLastContext(guildId))
  const navigate = useNavigate()

  const hasContextInUrl = guild && contextIdParam !== undefined
  const isDefaultInUrl = hasContextInUrl && contextIdParam === defaultId
  const isStalePreference =
    hasContextInUrl && !context && contextIdParam === lastContextId

  if (guildId !== undefined && (isDefaultInUrl || isStalePreference)) {
    return <Navigate {...guildLink(guildId)} replace search hash />
  }

  if (guild && !context && defaultId !== undefined) {
    const openDefaultContext = () => void navigate(guildLink(guild.guild.id))

    return (
      <ErrorState
        icon={SearchX}
        title="Context unavailable"
        variant="warning"
        description="This context doesn't exist in this guild or you can't access it."
        showDefaultActions={false}
        actions={[
          { label: "Open the default context", onClick: openDefaultContext },
        ]}
      />
    )
  }

  return <GuildOverview />
}

export const Route = createFileRoute("/guilds/$guildId/contexts/$contextId/")({
  component: GuildContextPage,
})
