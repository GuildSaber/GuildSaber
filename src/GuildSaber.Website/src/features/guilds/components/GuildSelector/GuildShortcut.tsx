import { Button } from "@/components/ui/button"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import type { GuildShortcutInfo } from "@/features/guilds/hooks/useGuildShortcuts"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"
import { cn } from "@/lib/utils"
import { NavLink } from "react-router"

interface Props {
  shortcut: GuildShortcutInfo
  showName?: boolean
  onSelect?: () => void
}

const GuildShortcut = ({ shortcut, showName = false, onSelect }: Props) => {
  const setSelectedGuild = useGuildsStore((state) => state.setSelectedGuild)

  const { guildId, name, to, unreadCount } = shortcut
  const label = name ?? `Guild #${guildId}`

  const handleSelect = () => {
    setSelectedGuild(guildId)
    onSelect?.()
  }

  return (
    <Button
      asChild
      size="icon-lg"
      variant="ghost"
      className={cn(
        "group hover:bg-muted dark:hover:bg-muted relative rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2",
        showName ? "h-11 w-full min-w-0 shrink justify-start px-2" : "max-lg:size-12",
      )}
    >
      <NavLink to={to} title={label} onClick={handleSelect}>
        <GuildAvatar
          guildId={guildId}
          name={name}
          className={cn(
            "ring-offset-background group-aria-[current=page]:ring-foreground/35 group-aria-[current=page]:ring-2 group-aria-[current=page]:ring-offset-2",
            showName ? "size-8" : "size-10 max-lg:size-12",
          )}
        />

        <span className={showName ? "mr-auto min-w-0 truncate" : "sr-only"}>{label}</span>
        <UnreadBadge count={unreadCount} floating={!showName} />
      </NavLink>
    </Button>
  )
}

export default GuildShortcut
