import { SearchX } from "lucide-react"
import ErrorState from "@/components/ErrorState"
import ContextSelector from "@/features/guilds/components/ContextSelector"
import GuildHeader from "@/features/guilds/components/GuildHeader"
import GuildMaps from "@/features/guilds/components/GuildMaps"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useSelectContext } from "@/features/guilds/hooks/useSelectContext"

const GuildOverview = () => {
  const { guild, contextId, isLoading } = useGuildRoute()
  const selectContext = useSelectContext()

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

  return (
    <main className="space-y-3">
      <GuildHeader />
      {guild && contextId !== undefined && (
        <ContextSelector
          contexts={guild.contexts}
          selectedId={contextId}
          onSelect={selectContext}
        />
      )}

      {guild?.contexts.length === 0 ? (
        <p className="text-sm text-muted-foreground" role="status">
          No ranking contexts yet.
        </p>
      ) : (
        <GuildMaps />
      )}
    </main>
  )
}

export default GuildOverview
