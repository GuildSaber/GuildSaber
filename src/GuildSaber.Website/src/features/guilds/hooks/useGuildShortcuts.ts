import type { Member } from "@/client"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { guildLink } from "@/features/guilds/utils/navigation"

export const useGuildShortcuts = (members: Member[]) => {
  const { guildId: routeGuildId, contextId, defaultId } = useGuildRoute()
  const savedGuildId = useGuildsStore((state) => state.selectedGuild)
  const lastContexts = useGuildsStore((state) => state.lastContexts)

  const shortcuts = members.map(({ guildId, guildName }) => ({
    guildId,
    name: guildName ?? `Guild #${guildId}`,
    link:
      guildId === routeGuildId
        ? guildLink(guildId, contextId, defaultId)
        : guildLink(guildId, lastContexts?.[guildId]),
  }))

  const activeGuildId = routeGuildId ?? savedGuildId
  const selected = shortcuts.find((guild) => guild.guildId === activeGuildId)

  return { shortcuts, selected }
}

export type GuildShortcutInfo = ReturnType<
  typeof useGuildShortcuts
>["shortcuts"][number]
