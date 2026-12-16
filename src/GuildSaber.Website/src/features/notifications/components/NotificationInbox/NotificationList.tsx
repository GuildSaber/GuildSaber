import { Button } from "@/components/ui/button"
import type { useNotifications } from "@/features/notifications/hooks/useNotifications"
import { cn } from "@/lib/utils"
import { BellOff, LoaderCircle } from "lucide-react"
import type { ReactNode } from "react"

interface Props {
  feed: ReturnType<typeof useNotifications>["feed"]
  onRetry: () => void
  children: ReactNode
  preview?: boolean
  unreadOnly?: boolean
}

const NotificationList = ({ feed, onRetry, children, preview = false, unreadOnly = false }: Props) => (
  <div className={cn("min-h-0", !preview && "flex-1 overflow-y-auto overscroll-contain")}>
    {feed.isPending && (
      <p role="status" className="text-muted-foreground flex items-center justify-center gap-2 p-5 text-sm">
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
        className={cn(
          "text-muted-foreground flex flex-col items-center gap-2 px-4 text-center text-sm",
          preview ? "pb-3 text-xs" : "h-full justify-center py-6",
        )}
      >
        {!preview && <BellOff aria-hidden className="size-6" />}
        <p>{unreadOnly ? "You’re all caught up." : "No notifications yet."}</p>
      </div>
    )}

    <ul className="divide-y">{children}</ul>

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
)

export default NotificationList
