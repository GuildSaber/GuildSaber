import { PopoverContent } from "@/components/ui/popover"
import GuildSetupShortcut from "@/features/guilds/components/GuildSelector/GuildSetupShortcut"
import GuildShortcut from "@/features/guilds/components/GuildSelector/GuildShortcut"
import type { GuildShortcutInfo } from "@/features/guilds/hooks/useGuildShortcuts"

interface Props {
  shortcuts: GuildShortcutInfo[]
  showSetup: boolean
  onSelect: () => void
}

const MenuGuildsSelector = ({ shortcuts, showSetup, onSelect }: Props) => (
  <PopoverContent sideOffset={10} align="end" className="max-h-80 w-64 overflow-y-auto p-1" aria-label="Your guilds">
    {shortcuts.map((shortcut) => (
      <GuildShortcut key={shortcut.guildId} shortcut={shortcut} showName onSelect={onSelect} />
    ))}

    {showSetup && <GuildSetupShortcut onSelect={onSelect} />}
  </PopoverContent>
)

export default MenuGuildsSelector
