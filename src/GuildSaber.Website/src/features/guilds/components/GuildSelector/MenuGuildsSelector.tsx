import { Plus } from "lucide-react"
import type { GuildShortcutInfo } from "@/features/guilds/hooks/useGuildShortcuts"
import { Button } from "@/components/ui/button"
import { PopoverContent } from "@/components/ui/popover"
import { Separator } from "@/components/ui/separator"
import GuildShortcut from "@/features/guilds/components/GuildSelector/GuildShortcut"

interface Props {
  shortcuts: GuildShortcutInfo[]
  onSelect: () => void
}

const MenuGuildsSelector = ({ shortcuts, onSelect }: Props) => (
  <PopoverContent
    sideOffset={10}
    align="end"
    className="max-h-80 w-auto max-w-72 min-w-30 overflow-y-auto p-0"
    aria-label="Your guilds"
  >
    {shortcuts.map((shortcut) => (
      <GuildShortcut
        key={shortcut.guildId}
        shortcut={shortcut}
        showName
        onSelect={onSelect}
      />
    ))}

    <Separator />

    <Button
      variant="ghost"
      disabled
      className="w-full justify-start gap-2 px-2 py-5"
    >
      <span className="flex size-8 items-center justify-center rounded bg-muted">
        <Plus className="size-5" />
      </span>
      More Guilds
    </Button>
  </PopoverContent>
)

export default MenuGuildsSelector
