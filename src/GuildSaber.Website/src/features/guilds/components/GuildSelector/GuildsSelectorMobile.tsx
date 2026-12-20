import type { Member } from "@/client"
import GuildShortcut from "@/features/guilds/components/GuildSelector/GuildShortcut"
import { useGuildShortcuts } from "@/features/guilds/hooks/useGuildShortcuts"

interface Props {
  members: Member[]
  onSelect: () => void
}

const GuildsSelectorMobile = ({ members, onSelect }: Props) => {
  const { shortcuts } = useGuildShortcuts(members)

  return (
    <nav
      aria-label="Your guilds"
      className="flex h-16 items-center gap-2 overflow-x-auto rounded-lg border bg-background px-2 shadow-xs dark:bg-input/30"
    >
      {shortcuts.map((shortcut) => (
        <GuildShortcut
          key={shortcut.guildId}
          shortcut={shortcut}
          onSelect={onSelect}
        />
      ))}
    </nav>
  )
}

export default GuildsSelectorMobile
