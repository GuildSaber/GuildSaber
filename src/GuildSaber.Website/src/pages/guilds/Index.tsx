import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import GuildHeader from "@/features/guilds/components/GuildHeader"
import GuildMaps from "@/features/guilds/components/GuildMaps"
import { contextPath, useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { selectLastContext, useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { SearchX } from "lucide-react"
import { Navigate, useLocation, useNavigate } from "react-router"

const HomeGuild = () => {
  const { guildId, contextIdParam, defaultId, guild, context, isLoading } = useGuildRoute()
  const lastContextId = useGuildsStore(selectLastContext(guildId))
  const { search } = useLocation()
  const navigate = useNavigate()

  const hasContextInUrl = guild && contextIdParam !== undefined
  const isDefaultInUrl = hasContextInUrl && contextIdParam === defaultId
  const isStalePreference = hasContextInUrl && !context && contextIdParam === lastContextId

  if (!guild && !isLoading) {
    return (
      <ErrorState
        icon={SearchX}
        title="Guild not found"
        variant="warning"
        description="The guild you're looking for doesn't exist or has been removed."
      />
    )
  }

  if (guildId !== undefined && (isDefaultInUrl || isStalePreference)) {
    return <Navigate replace to={`${contextPath(guildId)}${search}`} />
  }

  if (guild && !context && defaultId !== undefined) {
    const openDefaultContext = () => navigate(contextPath(guild.guild.id))

    return (
      <ErrorState
        icon={SearchX}
        title="Context unavailable"
        variant="warning"
        description="This context doesn't exist in this guild or you can't access it."
        showDefaultActions={false}
        actions={[{ label: "Open the default context", onClick: openDefaultContext }]}
      />
    )
  }

  return (
    <main className="space-y-3">
      <GuildHeader />
      <Separator className="my-6 h-0.5!" />

      {guild?.contexts.length === 0 ? (
        <p className="text-muted-foreground text-sm" role="status">
          No ranking contexts yet.
        </p>
      ) : (
        <GuildMaps />
      )}
    </main>
  )
}

export default HomeGuild
