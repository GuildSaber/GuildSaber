import type { Member, NotificationSummary } from "@/client"
import { GuildSetupShortcut, GuildShortcut, useGuildShortcuts } from "./GuildShortcut"

interface Props {
  members: Member[]
  summary?: NotificationSummary
  onSelect: () => void
}

const GuildsSelectorMobile = ({ members, summary, onSelect }: Props) => {
  const { shortcuts, showSetup } = useGuildShortcuts(members)

  return (
    <nav aria-label="Your guilds" className="bg-background dark:bg-input/30 flex items-center rounded-lg border">
      <div className="flex min-w-0 flex-1 items-center gap-2 overflow-x-auto p-2">
        {shortcuts.map((guild) => (
          <GuildShortcut key={guild.guildId} member={guild} summary={summary} onSelect={onSelect} />
        ))}
      </div>
      {showSetup && <GuildSetupShortcut onSelect={onSelect} />}
    </nav>
  )
}

export default GuildsSelectorMobile
