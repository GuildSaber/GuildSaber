import { contextPath, useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { useLocation, useNavigate } from "react-router"

const RESET_ON_SWITCH = ["page", "categories", "matchAnyCategory"]

export const useSelectContext = () => {
  const { guildId, contextId, defaultId } = useGuildRoute()
  const navigate = useNavigate()
  const { search } = useLocation()
  const setLastContext = useGuildsStore((state) => state.setLastContext)

  return (id?: number) => {
    if (guildId === undefined || id === undefined || id === contextId) {
      return
    }

    const params = new URLSearchParams(search)
    for (const key of RESET_ON_SWITCH) {
      params.delete(key)
    }

    setLastContext(guildId, id)
    navigate({ pathname: contextPath(guildId, id, defaultId), search: params.toString() })
  }
}
