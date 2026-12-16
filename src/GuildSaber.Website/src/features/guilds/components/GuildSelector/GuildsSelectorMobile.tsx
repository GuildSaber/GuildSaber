import type { Member, NotificationSummary } from "@/client"
import GuildSetupShortcut from "@/features/guilds/components/GuildSelector/GuildSetupShortcut"
import GuildShortcut from "@/features/guilds/components/GuildSelector/GuildShortcut"
import { useGuildShortcuts } from "@/features/guilds/hooks/useGuildShortcuts"

interface Props {
  members: Member[]
  summary?: NotificationSummary
  onSelect: () => void
}

const GuildsSelectorMobile = ({ members, summary, onSelect }: Props) => {
  const { shortcuts, showSetup } = useGuildShortcuts(members, summary)

  return (
    <nav aria-label="Your guilds" className="bg-background dark:bg-input/30 flex items-center rounded-lg border">
      <div className="flex min-w-0 flex-1 items-center gap-2 overflow-x-auto p-2">
        {shortcuts.map((shortcut) => (
          <GuildShortcut key={shortcut.guildId} shortcut={shortcut} onSelect={onSelect} />
        ))}
      </div>

      {showSetup && <GuildSetupShortcut onSelect={onSelect} />}
    </nav>
  )
}

export default GuildsSelectorMobile
