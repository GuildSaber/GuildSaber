import { useState } from "react"
import type { NotificationSummary, PlayerId } from "@/client"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import NotificationButton from "@/features/notifications/components/NotificationButton"
import NotificationInbox from "@/features/notifications/components/NotificationInbox"
import { unreadInGuild } from "@/features/notifications/utils/display"

interface Props {
  playerId: PlayerId
  summary?: NotificationSummary
  onRefresh: () => void
}

const DesktopNotifications = ({ playerId, summary, onRefresh }: Props) => {
  const [open, setOpen] = useState(false)

  const handleOpenChange = (value: boolean) => {
    setOpen(value)

    if (value) {
      onRefresh()
    }
  }

  return (
    <Popover open={open} onOpenChange={handleOpenChange}>
      <PopoverTrigger asChild>
        <NotificationButton
          count={unreadInGuild(summary)}
          className="aria-expanded:bg-accent aria-expanded:text-accent-foreground dark:aria-expanded:hover:bg-accent"
        />
      </PopoverTrigger>

      <PopoverContent
        aria-label="Notifications"
        side="right"
        align="start"
        sideOffset={14}
        collisionPadding={16}
        className="w-[26rem] overflow-hidden rounded-xl p-0"
      >
        <NotificationInbox
          playerId={playerId}
          summary={summary}
          onClose={() => setOpen(false)}
        />
      </PopoverContent>
    </Popover>
  )
}

export default DesktopNotifications
