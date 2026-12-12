import type { PlayerNotification } from "@/client"
import { Button } from "@/components/ui/button"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { cn } from "@/lib/utils"
import { formatDate } from "@/utils/time"
import { ArrowUpRight, Ban, CircleCheck, CircleMinus, Mail, MailOpen } from "lucide-react"
import { Link } from "react-router"
import { notificationGuidance, notificationTitle } from "./notifications"

interface Props {
  item: PlayerNotification
  writing: boolean
  onToggle: () => void
  onClose: () => void
  onExpand?: () => void
}

export function NotificationRow({ item, writing, onToggle, onClose, onExpand }: Props) {
  const setSelectedGuild = useGuildsStore((state) => state.setSelectedGuild)
  const title = notificationTitle(item.kind)
  const guidance = notificationGuidance(item.kind)
  const action = item.read ? "Mark as unread" : "Mark as read"
  const date = new Date(item.createdAt).toLocaleString()

  const logo = (
    <div className="relative mt-1 mr-2 shrink-0">
      <GuildAvatar guildId={item.guildId} name={item.guildName} />
      {(item.kind === "GuildApplicationAccepted" || item.kind === "GuildMemberUnbanned") && (
        <CircleCheck
          className="bg-card absolute -right-1 -bottom-1 size-4 rounded-full text-emerald-700 dark:text-emerald-400"
          aria-hidden
        />
      )}
      {(item.kind === "GuildApplicationRefused" || item.kind === "GuildMemberKicked") && (
        <CircleMinus
          className="bg-card absolute -right-1 -bottom-1 size-4 rounded-full text-amber-700 dark:text-amber-400"
          aria-hidden
        />
      )}
      {item.kind === "GuildMemberBanned" && (
        <Ban className="bg-card text-destructive absolute -right-1 -bottom-1 size-4 rounded-full" aria-hidden />
      )}
    </div>
  )
  const summary = (
    <>
      {logo}
      <span className="min-w-0 flex-1">
        <span className="flex items-center gap-2 text-xs">
          <span className="flex min-w-0 items-center gap-0.5">
            <span
              className={onExpand ? "truncate" : "wrap-anywhere underline-offset-2 group-hover:underline"}
              title={item.guildName}
            >
              {item.guildName}
            </span>
            {!onExpand && <ArrowUpRight aria-hidden className="size-3.5 shrink-0" />}
          </span>
          <time
            className="text-muted-foreground ml-auto flex shrink-0 items-center gap-1.5"
            dateTime={item.createdAt}
            title={date}
            aria-label={date}
          >
            {!item.read && <span className="bg-primary size-2 rounded-full" aria-hidden />}
            {formatDate(item.createdAt)}
          </time>
        </span>
        <span className={cn("mt-1 block whitespace-normal", item.read ? "text-muted-foreground" : "font-semibold")}>
          {!item.read && <span className="sr-only">Unread. </span>}
          {title}
        </span>
      </span>
    </>
  )

  if (onExpand) {
    return (
      <li>
        <Button
          variant="ghost"
          className="h-auto w-full justify-start gap-1 rounded-none py-2.5 pr-5 text-left font-normal"
          onClick={onExpand}
        >
          {summary}
        </Button>
      </li>
    )
  }

  return (
    <li
      className={cn(
        "grid grid-cols-[minmax(0,1fr)_auto] items-start gap-1 py-3 pr-1 pl-4",
        !item.read && "bg-primary/5",
      )}
    >
      <Link
        to={`/guilds/${item.guildId}`}
        className="group flex min-h-11 items-start gap-1 rounded text-sm focus-visible:ring-2"
        onClick={() => {
          if (!item.read && !writing) {
            onToggle()
          }

          setSelectedGuild(item.guildId)
          onClose()
        }}
      >
        <span className="sr-only">View guild </span>
        {summary}
      </Link>
      <Button
        type="button"
        variant="ghost"
        size="icon"
        className="text-muted-foreground -mt-2 max-lg:size-11"
        title={action}
        disabled={writing}
        aria-label={`${action} · ${item.guildName} · ${title}`}
        onClick={onToggle}
      >
        {item.read ? <Mail aria-hidden /> : <MailOpen aria-hidden />}
      </Button>
      {item.reason && (
        <p className="text-foreground/80 col-span-2 pr-3 pl-13 text-xs leading-relaxed wrap-anywhere whitespace-pre-wrap">
          {item.reason}
        </p>
      )}
      {guidance && <p className="text-muted-foreground col-span-2 pr-3 pl-13 text-xs leading-relaxed">{guidance}</p>}
    </li>
  )
}
