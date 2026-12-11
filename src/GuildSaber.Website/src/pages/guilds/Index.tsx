import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import GuildHeader from "@/features/guilds/components/GuildHeader"
import GuildMaps from "@/features/guilds/components/GuildMaps"
import { GuildContextProvider } from "@/features/guilds/contexts/guildContext"
import { contextPath, useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { selectLastContext, useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { Layers, SearchX } from "lucide-react"
import { Navigate, useLocation, useNavigate } from "react-router"

const HomeGuild = () => {
  const { guildId, contextIdParam, defaultId, guild, context, isLoading } = useGuildRoute()
  const lastContextId = useGuildsStore(selectLastContext(guildId))
  const { search } = useLocation()
  const navigate = useNavigate()

  const hasContextInUrl = guild && contextIdParam !== undefined
  const isDefaultInUrl = hasContextInUrl && contextIdParam === defaultId
  const isStalePreference = hasContextInUrl && !context && contextIdParam === lastContextId
  const openDefaultContext = () => navigate(`/guilds/${guildId}`)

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

  if (guild && !context) {
    return defaultId === undefined ? (
      <ErrorState
        icon={Layers}
        title="No contexts available"
        variant="muted"
        description="This guild has no ranking you can open yet."
        showDefaultActions={false}
      />
    ) : (
      <ErrorState
        icon={Layers}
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
      <GuildContextProvider guild={guild}>
        <GuildHeader />
        <Separator className="my-6 h-0.5!" />
        <GuildMaps />
      </GuildContextProvider>
    </main>
  )
}

export default HomeGuild
