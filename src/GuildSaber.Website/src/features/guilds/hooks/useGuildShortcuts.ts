import type { Member, NotificationSummary } from "@/client"
import { contextPath, useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { setupGuilds } from "@/features/guilds/membership"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { unreadInGuild } from "@/features/notifications/utils"

export const useGuildShortcuts = (members: Member[], summary?: NotificationSummary) => {
  const { guildId: routeGuildId, contextId, defaultId } = useGuildRoute()
  const savedGuildId = useGuildsStore((state) => state.selectedGuild)
  const lastContexts = useGuildsStore((state) => state.lastContexts)

  const activeGuildId = routeGuildId ?? savedGuildId
  const selected = members.find((member) => member.guildId === activeGuildId)
  const orderedMembers = selected ? [selected, ...members.filter((member) => member !== selected)] : members

  const shortcuts = orderedMembers.map(({ guildId, guildName }) => ({
    guildId,
    name: guildName ?? summary?.guilds.find((guild) => guild.guildId === guildId)?.guildName,
    to:
      guildId === routeGuildId
        ? contextPath(guildId, contextId, defaultId)
        : contextPath(guildId, lastContexts?.[guildId]),
    unreadCount: unreadInGuild(summary, guildId),
  }))

  const showSetup = setupGuilds.some(({ id }) => !members.some((member) => member.guildId === id))

  return { shortcuts, showSetup }
}

export type GuildShortcutInfo = ReturnType<typeof useGuildShortcuts>["shortcuts"][number]
