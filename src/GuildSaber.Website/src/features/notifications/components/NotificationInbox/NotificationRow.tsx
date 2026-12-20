import { Link } from "@tanstack/react-router"
import { Mail, MailOpen } from "lucide-react"
import type { PlayerNotification } from "@/client"
import { Button } from "@/components/ui/button"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { guildLink } from "@/features/guilds/utils/navigation"
import NotificationContent from "@/features/notifications/components/NotificationInbox/NotificationContent"
import {
  notificationGuidance,
  notificationTitle,
} from "@/features/notifications/utils/display"
import { cn } from "@/lib/utils"

interface Props {
  item: PlayerNotification
  isPending: boolean
  onToggle: () => void
  onClose: () => void
}

const NotificationRow = ({ item, isPending, onToggle, onClose }: Props) => {
  const setSelectedGuild = useGuildsStore((state) => state.setSelectedGuild)

  const guidance = notificationGuidance(item.kind)
  const action = item.read ? "Mark as unread" : "Mark as read"

  const handleOpenGuild = () => {
    if (!item.read && !isPending) {
      onToggle()
    }

    setSelectedGuild(item.guildId)
    onClose()
  }

  return (
    <li
      className={cn(
        "grid grid-cols-[minmax(0,1fr)_auto] items-start gap-1 py-3 pr-1 pl-4",
        !item.read && "bg-primary/5",
      )}
    >
      <Link
        {...guildLink(item.guildId)}
        className="group flex min-h-11 items-start gap-1 rounded text-sm focus-visible:ring-2"
        onClick={handleOpenGuild}
      >
        <span className="sr-only">View guild </span>
        <NotificationContent item={item} />
      </Link>

      <Button
        type="button"
        variant="ghost"
        size="icon"
        className="-mt-2 text-muted-foreground max-lg:size-11"
        title={action}
        disabled={isPending}
        aria-label={`${action} · ${item.guildName} · ${notificationTitle(item.kind)}`}
        onClick={onToggle}
      >
        {item.read ? <Mail aria-hidden /> : <MailOpen aria-hidden />}
      </Button>

      {item.reason && (
        <p className="col-span-2 pr-3 pl-13 text-xs leading-relaxed wrap-anywhere whitespace-pre-wrap text-foreground/80">
          {item.reason}
        </p>
      )}

      {guidance && (
        <p className="col-span-2 pr-3 pl-13 text-xs leading-relaxed text-muted-foreground">
          {guidance}
        </p>
      )}
    </li>
  )
}

export default NotificationRow
