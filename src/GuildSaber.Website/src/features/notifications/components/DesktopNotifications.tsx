import type { NotificationSummary, PlayerId } from "@/client"
import { Button } from "@/components/ui/button"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import NotificationInbox from "@/features/notifications/components/NotificationInbox"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"
import { unreadInGuild } from "@/features/notifications/utils"
import { Bell } from "lucide-react"
import { useState } from "react"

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
        <Button
          type="button"
          variant="ghost"
          className="h-10 w-full justify-start gap-3 px-1 text-base font-normal has-[>svg]:px-1"
        >
          <Bell className="size-5" aria-hidden />
          <span className="mr-auto">Notifications</span>
          <UnreadBadge count={unreadInGuild(summary)} />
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
        <NotificationInbox playerId={playerId} summary={summary} onClose={() => setOpen(false)} />
      </PopoverContent>
    </Popover>
  )
}

export default DesktopNotifications
