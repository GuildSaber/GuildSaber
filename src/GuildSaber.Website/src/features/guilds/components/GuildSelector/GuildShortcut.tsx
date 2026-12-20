import { Link } from "@tanstack/react-router"
import type { GuildShortcutInfo } from "@/features/guilds/hooks/useGuildShortcuts"
import { Button } from "@/components/ui/button"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"

interface Props {
  shortcut: GuildShortcutInfo
  showName?: boolean
  onSelect?: () => void
}

const GuildShortcut = ({ shortcut, showName = false, onSelect }: Props) => {
  const setSelectedGuild = useGuildsStore((state) => state.setSelectedGuild)

  const { guildId, name, link } = shortcut

  const handleSelect = () => {
    setSelectedGuild(guildId)
    onSelect?.()
  }

  if (showName) {
    return (
      <Button
        asChild
        variant="ghost"
        className="w-full justify-start gap-2 px-2 py-5"
      >
        <Link {...link} title={name} onClick={handleSelect}>
          <GuildAvatar guildId={guildId} name={name} className="size-8" />
          <span className="truncate">{name}</span>
        </Link>
      </Button>
    )
  }

  return (
    <Link
      {...link}
      title={name}
      aria-label={name}
      className="shrink-0 rounded-lg focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-ring"
      onClick={handleSelect}
    >
      <GuildAvatar guildId={guildId} name={name} className="max-lg:size-12" />
    </Link>
  )
}

export default GuildShortcut
