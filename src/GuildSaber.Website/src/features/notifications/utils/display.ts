import { isDefined } from "remeda"
import type { GuildId, NotificationKind, NotificationSummary } from "@/client"

export const unreadInGuild = (
  summary: NotificationSummary | undefined,
  guildId?: GuildId,
) => {
  if (!isDefined(guildId)) {
    return Number(summary?.unreadCount ?? 0)
  }

  return Number(
    summary?.guilds.find((guild) => guild.guildId === guildId)?.unreadCount ??
      0,
  )
}

export const unreadLabel = (count: number) =>
  `${count} unread notification${count === 1 ? "" : "s"}`

export const notificationTitle = (kind: NotificationKind) => {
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

export const notificationGuidance = (kind: NotificationKind) => {
  if (kind === "GuildMemberKicked" || kind === "GuildMemberUnbanned") {
    return "To return, open the guild page and join or apply again."
  }

  if (kind === "GuildMemberBanned") {
    return "You can’t join or apply while the ban is in effect."
  }
}
