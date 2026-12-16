import type { Member, NotificationSummary } from "@/client"
import { Button } from "@/components/ui/button"
import { Popover, PopoverTrigger } from "@/components/ui/popover"
import GuildShortcut from "@/features/guilds/components/GuildSelector/GuildShortcut"
import MenuGuildsSelector from "@/features/guilds/components/GuildSelector/MenuGuildsSelector"
import { useGuildShortcuts } from "@/features/guilds/hooks/useGuildShortcuts"
import { ChevronDown } from "lucide-react"
import { type RefObject, useRef, useState } from "react"
import { useResizeObserver } from "usehooks-ts"

// Size-10 shortcuts with gap-2 between them, in pixels.
const SLOT_SIZE = 40
const SLOT_GAP = 8

interface Props {
  members: Member[]
  summary?: NotificationSummary
}

const GuildsSelector = ({ members, summary }: Props) => {
  const { shortcuts, showSetup } = useGuildShortcuts(members, summary)
  const [open, setOpen] = useState(false)

  const shortcutsRef = useRef<HTMLDivElement>(null)
  const { width } = useResizeObserver({ ref: shortcutsRef as RefObject<HTMLDivElement>, box: "content-box" })

  const maxSlots = width === undefined ? 2 : Math.max(1, Math.floor((width + SLOT_GAP) / (SLOT_SIZE + SLOT_GAP)))
  const visibleShortcuts = shortcuts.slice(0, maxSlots)

  const close = () => setOpen(false)

  return (
    <nav
      aria-label="Your guilds"
      className="bg-background dark:bg-input/30 flex h-13 w-full shrink-0 items-center rounded-lg border shadow-xs"
    >
      <div ref={shortcutsRef} className="flex h-full min-w-0 flex-1 items-center gap-2 overflow-hidden px-1.5">
        {visibleShortcuts.map((shortcut, index) => (
          <GuildShortcut key={shortcut.guildId} shortcut={shortcut} showName={index === 0 && shortcuts.length <= 2} />
        ))}
      </div>

      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button type="button" className="group mr-1 ml-auto" variant="ghost" size="icon" aria-label="Your guilds">
            <ChevronDown className="text-muted-foreground size-5 transition group-data-[state=open]:rotate-180" />
          </Button>
        </PopoverTrigger>

        <MenuGuildsSelector shortcuts={shortcuts} showSetup={showSetup} onSelect={close} />
      </Popover>
    </nav>
  )
}

export default GuildsSelector
