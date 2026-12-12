import type { GuildId, NotificationSummary, PlayerExtended, PlayerId, PlayerNotification } from "@/client"
import type { QueryClient, QueryKey } from "@tanstack/react-query"

export const unreadInGuild = (summary: NotificationSummary | undefined, guildId?: GuildId) => {
  if (guildId === undefined) {
    return Number(summary?.unreadCount ?? 0)
  }

  return Number(summary?.guilds.find((guild) => guild.guildId === guildId)?.unreadCount ?? 0)
}

export const unreadLabel = (count: number) => `${count} unread notification${count === 1 ? "" : "s"}`

export function notificationTitle(kind: PlayerNotification["kind"]) {
  switch (kind) {
    case "GuildApplicationAccepted":
      return "Application accepted"

    case "GuildApplicationRefused":
      return "Application refused"

    case "GuildMemberKicked":
      return "Removed from this guild"

    case "GuildMemberBanned":
      return "Banned from this guild"

    case "GuildMemberUnbanned":
      return "Guild ban lifted"

    default:
      return "Guild update"
  }
}

export function notificationGuidance(kind: PlayerNotification["kind"]) {
  if (kind === "GuildMemberKicked" || kind === "GuildMemberUnbanned") {
    return "To return, open the guild page and join or apply again."
  }

  if (kind === "GuildMemberBanned") {
    return "You can’t join or apply while the ban is in effect."
  }
}

export function resetStaleSession(client: QueryClient, queryKey: QueryKey, playerId: PlayerId | undefined) {
  if (playerId !== undefined && client.getQueryData<PlayerExtended | null>(queryKey)?.player.id === playerId) {
    // Invalidation alone leaves the previous account's private messages visible if the refresh fails.
    return client.resetQueries({ queryKey, exact: true })
  }
}

// Another tab can change the session cookie while this tab still shows the previous player.
export function requireInboxOwner<T extends { playerId: PlayerId }>(
  result: { data?: T; response?: Response },
  playerId: PlayerId | undefined,
  refreshSession: () => void,
) {
  if (result.data?.playerId !== undefined && result.data.playerId === playerId) {
    return result.data
  }

  if (result.response?.status === 401 || result.data) {
    refreshSession()
  }

  throw new Error("Could not load notifications.")
}
