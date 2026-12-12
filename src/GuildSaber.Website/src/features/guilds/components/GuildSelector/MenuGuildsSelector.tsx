import type { Member, NotificationSummary } from "@/client"
import { PopoverContent } from "@/components/ui/popover"
import { GuildSetupShortcut, GuildShortcut } from "./GuildShortcut"

interface Props {
  members: Member[]
  showSetup: boolean
  summary?: NotificationSummary
  onSelect: () => void
}

const MenuGuildsSelector = ({ members, showSetup, summary, onSelect }: Props) => (
  <PopoverContent sideOffset={10} align="end" className="max-h-80 w-64 overflow-y-auto p-1" aria-label="Your guilds">
    {members.map((guild) => (
      <GuildShortcut key={guild.guildId} member={guild} summary={summary} showName onSelect={onSelect} />
    ))}
    {showSetup && <GuildSetupShortcut onSelect={onSelect} />}
  </PopoverContent>
)

export default MenuGuildsSelector
