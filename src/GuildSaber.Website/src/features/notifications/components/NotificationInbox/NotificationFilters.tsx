import { isDefined } from "remeda"
import type { GuildId, GuildNotificationSummary } from "@/client"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { cn } from "@/lib/utils"

interface Props {
  guilds: GuildNotificationSummary[]
  guildId?: GuildId
  unreadOnly: boolean
  onGuildChange: (guildId?: GuildId) => void
  onUnreadChange: (unreadOnly: boolean) => void
}

const NotificationFilters = ({
  guilds,
  guildId,
  unreadOnly,
  onGuildChange,
  onUnreadChange,
}: Props) => {
  const handleGuildChange = (value: string) => {
    onGuildChange(value === "all" ? undefined : Number(value))
  }

  return (
    <div className="flex shrink-0 items-center gap-2 border-b px-4 pb-3">
      <ButtonGroup
        aria-label="Filter notifications"
        className="shrink-0 rounded-lg bg-muted p-1"
      >
        {[false, true].map((unread) => (
          <Button
            key={String(unread)}
            type="button"
            size="xs"
            variant={unread === unreadOnly ? "secondary" : "ghost"}
            className={cn(
              "text-xs max-lg:h-9",
              unread === unreadOnly && "bg-card shadow-sm",
            )}
            aria-pressed={unread === unreadOnly}
            onClick={() => onUnreadChange(unread)}
          >
            {unread ? "Unread" : "All"}
          </Button>
        ))}
      </ButtonGroup>

      {(guilds.length > 1 || isDefined(guildId)) && (
        <Select
          value={!isDefined(guildId) ? "all" : String(guildId)}
          onValueChange={handleGuildChange}
        >
          <SelectTrigger
            aria-label="Filter by guild"
            className="ml-auto min-w-0 text-xs *:data-[slot=select-value]:block *:data-[slot=select-value]:truncate max-lg:data-[size=default]:h-11"
          >
            <SelectValue />
          </SelectTrigger>

          <SelectContent
            align="end"
            className="max-w-[min(18rem,calc(100vw-2rem))]"
          >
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
  )
}

export default NotificationFilters
