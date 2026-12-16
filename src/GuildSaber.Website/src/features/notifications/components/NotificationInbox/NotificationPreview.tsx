import type { GuildId, NotificationSummary, PlayerId } from "@/client"
import { Button } from "@/components/ui/button"
import NotificationContent from "@/features/notifications/components/NotificationInbox/NotificationContent"
import NotificationList from "@/features/notifications/components/NotificationInbox/NotificationList"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"
import { useNotifications } from "@/features/notifications/hooks/useNotifications"
import { unreadInGuild } from "@/features/notifications/utils"
import { Bell, ChevronRight } from "lucide-react"

interface Props {
  playerId: PlayerId
  summary?: NotificationSummary
  onExpand: (guildId?: GuildId) => void
}

const NotificationPreview = ({ playerId, summary, onExpand }: Props) => {
  const { feed, refresh } = useNotifications(playerId, { unreadOnly: false, pageSize: 2 })
  const hasMultipleGuilds = (summary?.guilds.length ?? 0) > 1

  return (
    <section className="flex min-h-0 flex-col">
      <Button
        variant="ghost"
        className="h-12 w-full justify-start gap-2 rounded-none px-4 has-[>svg]:px-4"
        onClick={() => onExpand()}
      >
        <Bell aria-hidden className="size-5" />
        <span>Notifications</span>
        <UnreadBadge count={unreadInGuild(summary)} />

        <ChevronRight className="text-muted-foreground ml-auto" aria-hidden />
      </Button>

      <NotificationList feed={feed} onRetry={refresh} preview>
        {feed.data?.map((item) => (
          <li key={item.id}>
            <Button
              variant="ghost"
              className="h-auto w-full justify-start gap-1 rounded-none py-2.5 pr-5 text-left font-normal"
              onClick={() => onExpand(hasMultipleGuilds ? item.guildId : undefined)}
            >
              <NotificationContent item={item} preview />
            </Button>
          </li>
        ))}
      </NotificationList>
    </section>
  )
}

export default NotificationPreview
