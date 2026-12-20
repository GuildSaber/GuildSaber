import { Filter } from "lucide-react"
import { SidebarPortal } from "@/components/SideBar"
import GuildMapsFilters from "@/features/guilds/components/GuildMaps/GuildMapsFilters"
import GuildMapsList from "@/features/guilds/components/GuildMaps/GuildMapsList"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"

const GuildMaps = () => {
  const { guild, contextId } = useGuildRoute()

  const categories = guild?.categories.filter(
    (category) => category.contextId === contextId,
  )

  return (
    <section className="relative">
      <GuildMapsList />

      <SidebarPortal title="Filters" icon={Filter}>
        <GuildMapsFilters categories={categories} />
      </SidebarPortal>
    </section>
  )
}

export default GuildMaps
