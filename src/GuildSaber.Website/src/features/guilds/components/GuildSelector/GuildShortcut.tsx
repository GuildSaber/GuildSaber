import type { Member, NotificationSummary } from "@/client"
import { Button } from "@/components/ui/button"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import { contextPath } from "@/features/guilds/hooks/useGuildRoute"
import { setupGuilds } from "@/features/guilds/membership"
import { selectLastContext, useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { unreadInGuild } from "@/features/notifications/notifications"
import { UnreadBadge } from "@/features/notifications/UnreadBadge"
import { cn } from "@/lib/utils"
import { Compass } from "lucide-react"
import { Link, NavLink, useParams } from "react-router"

export function useGuildShortcuts(members: Member[]) {
  const { guildId: routeGuildId } = useParams()
  const savedGuild = useGuildsStore((state) => state.selectedGuild)
  const guildId = routeGuildId === undefined ? savedGuild : Number(routeGuildId)
  const selected = members.find((member) => member.guildId === guildId)

  return {
    shortcuts: selected ? [selected, ...members.filter((member) => member !== selected)] : members,
    showSetup: setupGuilds.some(({ id }) => !members.some((member) => member.guildId === id)),
  }
}

interface Props {
  member: Member
  summary?: NotificationSummary
  showName?: boolean
  onSelect?: () => void
}

export function GuildShortcut({ member, summary, showName = false, onSelect }: Props) {
  const { guildId } = member
  const params = useParams()
  const lastContextId = useGuildsStore(selectLastContext(guildId))
  const contextId = params.guildId === String(guildId) ? params.contextId : lastContextId
  const setSelectedGuild = useGuildsStore((state) => state.setSelectedGuild)
  const name = member.guildName ?? summary?.guilds.find((guild) => guild.guildId === guildId)?.guildName
  const label = name ?? `Guild #${guildId}`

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
      <NavLink
        to={contextPath(guildId, contextId)}
        title={label}
        onClick={() => {
          setSelectedGuild(guildId)
          onSelect?.()
        }}
      >
        <GuildAvatar
          guildId={guildId}
          name={name}
          className={cn(
            "ring-offset-background group-aria-[current=page]:ring-foreground/35 group-aria-[current=page]:ring-2 group-aria-[current=page]:ring-offset-2",
            showName ? "size-8" : "size-10 max-lg:size-12",
          )}
        />
        <span className={showName ? "mr-auto min-w-0 truncate" : "sr-only"}>{label}</span>
        <UnreadBadge count={unreadInGuild(summary, guildId)} floating={!showName} />
      </NavLink>
    </Button>
  )
}

export function GuildSetupShortcut({ onSelect }: { onSelect: () => void }) {
  return (
    <Button asChild variant="ghost" className="h-11 justify-start max-lg:gap-1.5 max-lg:px-2 lg:w-full">
      <Link to="/auth" onClick={onSelect}>
        <Compass aria-hidden />{" "}
        <span>
          Join<span className="max-lg:sr-only"> a guild</span>
        </span>
      </Link>
    </Button>
  )
}
