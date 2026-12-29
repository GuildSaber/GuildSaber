import type { ReactNode } from "react"
import { ArrowUpRight, Ban, CircleCheck, CircleMinus } from "lucide-react"
import type { NotificationKind, PlayerNotification } from "@/client"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import { notificationTitle } from "@/features/notifications/utils/display"
import { cn } from "@/lib/utils"
import { formatDate } from "@/utils/time"

const iconClass = "bg-card absolute -right-1 -bottom-1 size-4 rounded-full"
const positive = (
  <CircleCheck
    className={cn(iconClass, "text-emerald-700 dark:text-emerald-400")}
    aria-hidden
  />
)
const negative = (
  <CircleMinus
    className={cn(iconClass, "text-amber-700 dark:text-amber-400")}
    aria-hidden
  />
)
const notificationIcons = {
  GuildApplicationAccepted: positive,
  GuildMemberUnbanned: positive,
  GuildApplicationRefused: negative,
  GuildMemberKicked: negative,
  GuildMemberBanned: (
    <Ban className={cn(iconClass, "text-destructive")} aria-hidden />
  ),
} satisfies Record<NotificationKind, ReactNode>

interface Props {
  item: PlayerNotification
}

const NotificationContent = ({ item }: Props) => {
  const date = new Date(item.createdAt).toLocaleString()

  return (
    <>
      <span className="relative mt-1 mr-2 shrink-0">
        <GuildAvatar guildId={item.guildId} name={item.guildName} />
        {notificationIcons[item.kind]}
      </span>

      <span className="min-w-0 flex-1">
        <span className="flex items-center gap-2 text-xs">
          <span className="flex min-w-0 items-center gap-0.5">
            <span
              className="wrap-anywhere underline-offset-2 group-hover:underline"
              title={item.guildName}
            >
              {item.guildName}
            </span>
            <ArrowUpRight aria-hidden className="size-3.5 shrink-0" />
          </span>

          <time
            className="ml-auto flex shrink-0 items-center gap-1.5 text-muted-foreground"
            dateTime={item.createdAt}
            title={date}
            aria-label={date}
          >
            {!item.read && (
              <span className="size-2 rounded-full bg-primary" aria-hidden />
            )}
            {formatDate(item.createdAt)}
          </time>
        </span>

        <span
          className={cn(
            "mt-1 block whitespace-normal",
            item.read ? "text-muted-foreground" : "font-semibold",
          )}
        >
          {!item.read && <span className="sr-only">Unread. </span>}
          {notificationTitle(item.kind)}
        </span>
      </span>
    </>
  )
}

export default NotificationContent
