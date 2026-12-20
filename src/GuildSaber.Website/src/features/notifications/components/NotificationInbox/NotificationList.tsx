import type { ReactNode } from "react"
import { BellOff, LoaderCircle } from "lucide-react"
import type { useNotifications } from "@/features/notifications/hooks/useNotifications"
import { Button } from "@/components/ui/button"

interface Props {
  feed: ReturnType<typeof useNotifications>["feed"]
  onRetry: () => void
  children: ReactNode
  unreadOnly: boolean
}

const NotificationList = ({ feed, onRetry, children, unreadOnly }: Props) => (
  <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain">
    {feed.isPending && (
      <p
        role="status"
        className="flex items-center justify-center gap-2 p-5 text-sm text-muted-foreground"
      >
        <LoaderCircle aria-hidden className="size-4 animate-spin" />
        Loading notifications…
      </p>
    )}

    {feed.isError && !feed.isFetchNextPageError && (
      <div className="flex items-center justify-between gap-2 p-4 text-sm">
        <p role="status">Couldn’t refresh notifications.</p>

        <Button variant="outline" size="sm" onClick={onRetry}>
          Retry
        </Button>
      </div>
    )}

    {feed.isSuccess && feed.data.length === 0 && (
      <div
        role="status"
        className="flex h-full flex-col items-center justify-center gap-2 px-4 py-6 text-center text-sm text-muted-foreground"
      >
        <BellOff aria-hidden className="size-6" />
        <p>{unreadOnly ? "You’re all caught up." : "No notifications yet."}</p>
      </div>
    )}

    <ul className="divide-y">{children}</ul>

    {feed.hasNextPage && (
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
)

export default NotificationList
