import { ArrowLeft, Bell, CheckCheck, RefreshCw } from "lucide-react"
import { useState } from "react"
import { isDefined } from "remeda"
import type { GuildId, NotificationSummary, PlayerId } from "@/client"
import { Button } from "@/components/ui/button"
import NotificationFilters from "@/features/notifications/components/NotificationInbox/NotificationFilters"
import NotificationList from "@/features/notifications/components/NotificationInbox/NotificationList"
import NotificationRow from "@/features/notifications/components/NotificationInbox/NotificationRow"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"
import { useNotificationRead } from "@/features/notifications/hooks/useNotificationRead"
import { useNotifications } from "@/features/notifications/hooks/useNotifications"
import { unreadInGuild } from "@/features/notifications/utils/display"
import { cn } from "@/lib/utils"

interface Props {
  playerId: PlayerId
  summary?: NotificationSummary
  onClose: () => void
  onBack?: () => void
}

const NotificationInbox = ({ playerId, summary, onClose, onBack }: Props) => {
  const [guildId, setGuildId] = useState<GuildId>()
  const [unreadOnly, setUnreadOnly] = useState(false)

  const { feed, refresh } = useNotifications(playerId, {
    guildId,
    unreadOnly,
    pageSize: 20,
  })
  const change = useNotificationRead(playerId)

  const count = unreadInGuild(summary, guildId)

  // Keep notifications that arrived after the displayed page unread.
  const throughId = feed.data?.[0]?.id

  const handleMarkAllRead = () => {
    if (throughId) {
      change.mutate({ throughId, guildId })
    }
  }

  return (
    <section className="flex h-[min(36rem,calc(100dvh-3rem))] min-h-0 flex-col">
      <div className="flex shrink-0 items-center gap-2 p-4 pb-3 max-lg:pr-14 max-lg:pl-2">
        {onBack && (
          <Button
            variant="ghost"
            size="icon-lg"
            aria-label="Back to menu"
            onClick={onBack}
          >
            <ArrowLeft />
          </Button>
        )}

        <h2 className="flex items-center gap-2 font-semibold">
          <Bell aria-hidden className="size-5" />
          <span>Notifications</span>
          <UnreadBadge count={count} />
        </h2>
      </div>

      <NotificationFilters
        guilds={summary?.guilds ?? []}
        guildId={guildId}
        unreadOnly={unreadOnly}
        onGuildChange={setGuildId}
        onUnreadChange={setUnreadOnly}
      />

      <NotificationList
        key={`${guildId}-${unreadOnly}`}
        feed={feed}
        onRetry={refresh}
        unreadOnly={unreadOnly}
      >
        {feed.data?.map((item) => (
          <NotificationRow
            key={item.id}
            item={item}
            isPending={change.isPending}
            onToggle={() => change.mutate({ id: item.id, read: !item.read })}
            onClose={onClose}
          />
        ))}
      </NotificationList>

      <footer className="flex shrink-0 items-center justify-between gap-2 border-t px-3 py-1.5">
        <Button
          size="sm"
          variant="ghost"
          className="text-xs max-lg:h-11"
          disabled={!throughId || !count || change.isPending}
          onClick={handleMarkAllRead}
        >
          <CheckCheck />
          {!isDefined(guildId) ? "Mark all as read" : "Mark guild as read"}
        </Button>

        <span role="status" className="sr-only">
          {change.data}
        </span>

        <Button
          size="icon"
          variant="ghost"
          className="max-lg:size-11"
          aria-label="Refresh notifications"
          disabled={feed.isFetching}
          onClick={refresh}
        >
          <RefreshCw className={cn(feed.isFetching && "animate-spin")} />
        </Button>
      </footer>
    </section>
  )
}

export default NotificationInbox
