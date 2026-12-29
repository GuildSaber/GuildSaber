import { useNavigate } from "@tanstack/react-router"
import { isDefined } from "remeda"
import type { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { contextSearch, guildLink } from "@/features/guilds/utils/navigation"

export const useSelectContext = ({
  guild,
  guildId,
  contextId,
  defaultId,
}: ReturnType<typeof useGuildRoute>) => {
  const navigate = useNavigate()
  const setLastContext = useGuildsStore((state) => state.setLastContext)

  return (id: number) => {
    const target = guild?.contexts.find((context) => context.id === id)

    if (!isDefined(guildId) || !target || id === contextId) {
      return
    }

    const link = guildLink(guildId, id, defaultId)

    setLastContext(guildId, id)
    void navigate({
      ...link,
      search: (prev) => ({ ...contextSearch(prev), ...link.search }),
      resetScroll: false,
    })
  }
}
