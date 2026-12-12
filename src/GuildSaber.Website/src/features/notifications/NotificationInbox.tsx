import type { GuildId, NotificationSummary, PlayerId } from "@/client"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { cn } from "@/lib/utils"
import { ArrowLeft, Bell, BellOff, CheckCheck, ChevronRight, LoaderCircle, RefreshCw } from "lucide-react"
import { useState } from "react"
import { NotificationRow } from "./NotificationRow"
import { unreadInGuild } from "./notifications"
import { UnreadBadge } from "./UnreadBadge"
import { useNotificationRead, useNotifications } from "./useNotifications"

interface Props {
  playerId: PlayerId
  summary?: NotificationSummary
  onRefresh: () => void
}

interface InboxProps extends Props {
  onClose: () => void
  preview?: boolean
  initialGuildId?: GuildId
  onExpand?: (guildId?: GuildId) => void
  onBack?: () => void
}

export function DesktopNotifications(props: Props) {
  const [open, setOpen] = useState(false)

  return (
    <Popover
      open={open}
      onOpenChange={(value) => {
        setOpen(value)

        if (value) {
          props.onRefresh()
        }
      }}
    >
      <PopoverTrigger asChild>
        <Button
          type="button"
          variant="ghost"
          className="h-10 w-full justify-start gap-3 px-1 text-base font-normal has-[>svg]:px-1"
        >
          <Bell className="size-5" aria-hidden /> <span className="mr-auto">Notifications</span>
          <UnreadBadge count={unreadInGuild(props.summary)} />
        </Button>
      </PopoverTrigger>
      <PopoverContent
        aria-label="Notifications"
        side="right"
        align="start"
        sideOffset={14}
        collisionPadding={16}
        className="w-[26rem] overflow-hidden rounded-xl p-0"
      >
        <NotificationInbox {...props} onClose={() => setOpen(false)} />
      </PopoverContent>
    </Popover>
  )
}

export function NotificationInbox({
  playerId,
  summary,
  onClose,
  onRefresh,
  onBack,
  onExpand,
  initialGuildId,
  preview = false,
}: InboxProps) {
  const [guildId, setGuildId] = useState(initialGuildId)
  const [unreadOnly, setUnreadOnly] = useState(false)
  const guilds = summary?.guilds ?? []
  const hasMultipleGuilds = guilds.length > 1
  const count = unreadInGuild(summary, guildId)
  const feed = useNotifications(playerId, { guildId, unreadOnly, pageSize: preview ? 2 : 20 })
  const change = useNotificationRead(playerId)
  const items = feed.data?.pages.flatMap((page) => page.data) ?? []
  // Bound bulk actions to the newest delivery in the displayed list, even if a newer one has just arrived.
  const throughId = items[0]?.id

  function refresh() {
    onRefresh()
    void feed.refetch()
  }

  const heading = (
    <>
      <Bell aria-hidden className="size-5" />
      <span>Notifications</span>
      <UnreadBadge count={count} />
    </>
  )

  return (
    <section className={cn("flex min-h-0 flex-col", !preview && "h-[min(36rem,calc(100dvh-3rem))]")}>
      {preview ? (
        <Button
          variant="ghost"
          className="h-12 w-full justify-start gap-2 rounded-none px-4 has-[>svg]:px-4"
          onClick={() => onExpand?.()}
        >
          {heading}
          <ChevronRight className="text-muted-foreground ml-auto" aria-hidden />
        </Button>
      ) : (
        <>
          <div className="flex shrink-0 items-center gap-2 p-4 pb-3 max-lg:pr-14 max-lg:pl-2">
            {onBack && (
              <Button variant="ghost" size="icon-lg" aria-label="Back to menu" onClick={onBack}>
                <ArrowLeft />
              </Button>
            )}
            <h2 className="flex items-center gap-2 font-semibold">{heading}</h2>
          </div>
          <div className="flex shrink-0 items-center gap-2 border-b px-4 pb-3">
            <ButtonGroup aria-label="Filter notifications" className="bg-muted shrink-0 rounded-lg p-1">
              {[false, true].map((unread) => (
                <Button
                  key={String(unread)}
                  type="button"
                  size="xs"
                  variant={unread === unreadOnly ? "secondary" : "ghost"}
                  className={cn("text-xs max-lg:h-9", unread === unreadOnly && "bg-card shadow-sm")}
                  aria-pressed={unread === unreadOnly}
                  onClick={() => setUnreadOnly(unread)}
                >
                  {unread ? "Unread" : "All"}
                </Button>
              ))}
            </ButtonGroup>
            {(hasMultipleGuilds || guildId !== undefined) && (
              <Select
                value={guildId === undefined ? "all" : String(guildId)}
                onValueChange={(value) => setGuildId(value === "all" ? undefined : Number(value))}
              >
                <SelectTrigger
                  aria-label="Filter by guild"
                  className="ml-auto min-w-0 text-xs *:data-[slot=select-value]:block *:data-[slot=select-value]:truncate max-lg:data-[size=default]:h-11"
                >
                  <SelectValue />
                </SelectTrigger>
                <SelectContent align="end" className="max-w-[min(18rem,calc(100vw-2rem))]">
                  <SelectItem value="all">All guilds</SelectItem>
                  {guilds.map((guild) => (
                    <SelectItem
                      key={guild.guildId}
                      value={String(guild.guildId)}
                      className="wrap-anywhere max-lg:min-h-11"
                    >
                      {guild.guildName}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </div>
        </>
      )}
      <div
        key={`${guildId}-${unreadOnly}`}
        className={cn("min-h-0", !preview && "flex-1 overflow-y-auto overscroll-contain")}
      >
        {feed.isPending && (
          <p role="status" className="text-muted-foreground flex items-center justify-center gap-2 p-5 text-sm">
            <LoaderCircle aria-hidden className="size-4 animate-spin" /> Loading notifications…
          </p>
        )}
        {feed.isError && !feed.isFetchNextPageError && (
          <div className="flex items-center justify-between gap-2 p-4 text-sm">
            <p role="status">Couldn’t refresh notifications.</p>
            <Button variant="outline" size="sm" onClick={refresh}>
              Retry
            </Button>
          </div>
        )}
        {feed.isSuccess && items.length === 0 && (
          <div
            role="status"
            className={cn(
              "text-muted-foreground flex flex-col items-center gap-2 px-4 text-center text-sm",
              preview ? "pb-3 text-xs" : "h-full justify-center py-6",
            )}
          >
            {!preview && <BellOff aria-hidden className="size-6" />}
            <p>{unreadOnly ? "You’re all caught up." : "No notifications yet."}</p>
          </div>
        )}
        <ul className="divide-y">
          {items.map((item) => (
            <NotificationRow
              key={item.id}
              item={item}
              writing={change.isPending}
              onToggle={() => change.mutate({ id: item.id, read: !item.read })}
              onClose={onClose}
              onExpand={preview ? () => onExpand?.(hasMultipleGuilds ? item.guildId : undefined) : undefined}
            />
          ))}
        </ul>
        {!preview && feed.hasNextPage && (
          <Button
            className="h-11 w-full rounded-none"
            variant="ghost"
            disabled={feed.isFetching}
            onClick={() => void feed.fetchNextPage()}
          >
            {feed.isFetchingNextPage && <LoaderCircle className="animate-spin" />}
            {feed.isFetchNextPageError ? "Retry loading more" : "Load more"}
          </Button>
        )}
      </div>
      {!preview && (
        <footer className="flex shrink-0 items-center justify-between gap-2 border-t px-3 py-1.5">
          <Button
            size="sm"
            variant="ghost"
            className="text-xs max-lg:h-11"
            disabled={!throughId || !count || change.isPending}
            onClick={() => throughId && change.mutate({ throughId, guildId })}
          >
            <CheckCheck />
            {guildId === undefined ? "Mark all as read" : "Mark guild as read"}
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
      )}
    </section>
  )
}
