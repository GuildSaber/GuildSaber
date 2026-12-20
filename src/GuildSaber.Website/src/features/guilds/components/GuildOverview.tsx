import ErrorState from "@/components/ErrorState"
import { Separator } from "@/components/ui/separator"
import GuildHeader from "@/features/guilds/components/GuildHeader"
import GuildMaps from "@/features/guilds/components/GuildMaps"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { SearchX } from "lucide-react"

const GuildOverview = () => {
  const { guild, isLoading } = useGuildRoute()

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

export default GuildOverview
