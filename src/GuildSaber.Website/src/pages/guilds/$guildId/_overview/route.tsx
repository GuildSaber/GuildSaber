import {
  createFileRoute,
  Navigate,
  Outlet,
  useNavigate,
} from "@tanstack/react-router"
import { Filter, SearchX } from "lucide-react"
import ErrorState from "@/components/ErrorState"
import { SidebarPortal } from "@/components/SideBar"
import ContextSelector from "@/features/guilds/components/ContextSelector"
import GuildHeader from "@/features/guilds/components/GuildHeader"
import GuildMapsFilters from "@/features/guilds/components/GuildMaps/GuildMapsFilters"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useSelectContext } from "@/features/guilds/hooks/useSelectContext"
import {
  selectLastContext,
  useGuildsStore,
} from "@/features/guilds/stores/guildsStore"
import { guildLink } from "@/features/guilds/utils/navigation"

const GuildOverview = () => {
  const {
    guildId,
    contextId,
    contextIdParam,
    defaultId,
    guild,
    context,
    isLoading,
  } = useGuildRoute()
  const selectContext = useSelectContext()
  const lastContextId = useGuildsStore(selectLastContext(guildId))
  const navigate = useNavigate()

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

  const categories = guild?.categories.filter(
    (category) => category.contextId === contextId,
  )

  return (
    <main key={guildId} className="space-y-3">
      <GuildHeader />
      <div className="border-b">
        {guild && contextId !== undefined && (
          <ContextSelector
            contexts={guild.contexts}
            selectedId={contextId}
            onSelect={selectContext}
          />
        )}
      </div>

      {guild?.contexts.length === 0 ? (
        <p className="text-sm text-muted-foreground" role="status">
          No ranking contexts yet.
        </p>
      ) : (
        <section className="relative">
          <Outlet />
          <SidebarPortal title="Filters" icon={Filter}>
            <GuildMapsFilters categories={categories} />
          </SidebarPortal>
        </section>
      )}
    </main>
  )
}

export const Route = createFileRoute("/guilds/$guildId/_overview")({
  component: GuildOverview,
})
