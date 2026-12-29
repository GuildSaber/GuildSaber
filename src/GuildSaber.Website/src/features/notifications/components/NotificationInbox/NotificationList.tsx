import type { ReactNode } from "react"
import { BellOff, LoaderCircle } from "lucide-react"
import type { useNotifications } from "@/features/notifications/hooks/useNotifications"
import { Button } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"

interface Props {
  feed: ReturnType<typeof useNotifications>["feed"]
  onRetry: () => void
  children: ReactNode
  unreadOnly: boolean
}

const NotificationList = ({ feed, onRetry, children, unreadOnly }: Props) => (
  <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain">
    {feed.isPending && (
      <div
        role="status"
        aria-label="Loading notifications"
        className="divide-y"
      >
        {Array.from({ length: 3 }, (_, index) => (
          <div key={index} className="flex items-start gap-3 px-4 py-3">
            <Skeleton className="mt-1 size-10 shrink-0 rounded-lg" />
            <div className="flex-1 space-y-2">
              <div className="flex items-center justify-between">
                <Skeleton className="h-3 w-2/5" />
                <Skeleton className="h-3 w-10" />
              </div>
              <Skeleton className="h-4 w-4/5" />
            </div>
            <Skeleton className="size-4" />
          </div>
        ))}
      </div>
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
