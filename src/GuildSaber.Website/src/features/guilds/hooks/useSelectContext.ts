import { useNavigate } from "@tanstack/react-router"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { contextSearch, guildLink } from "@/features/guilds/utils/navigation"

export const useSelectContext = () => {
  const { guild, guildId, contextId, defaultId } = useGuildRoute()
  const navigate = useNavigate()
  const setLastContext = useGuildsStore((state) => state.setLastContext)

  return (id: number) => {
    const target = guild?.contexts.find((context) => context.id === id)

    if (guildId === undefined || !target || id === contextId) {
      return
    }

    setLastContext(guildId, id)
    void navigate({
      ...guildLink(guildId, id, defaultId),
      search: contextSearch,
      resetScroll: false,
    })
  }
}
