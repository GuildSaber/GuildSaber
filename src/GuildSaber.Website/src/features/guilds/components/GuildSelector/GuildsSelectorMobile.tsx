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
      className="bg-background dark:bg-input/30 flex h-16 items-center gap-2 overflow-x-auto rounded-lg border px-2 shadow-xs"
    >
      {shortcuts.map((shortcut) => (
        <GuildShortcut key={shortcut.guildId} shortcut={shortcut} onSelect={onSelect} />
      ))}
    </nav>
  )
}

export default GuildsSelectorMobile
