import type { Member, NotificationSummary } from "@/client"
import { Button } from "@/components/ui/button"
import { Popover, PopoverTrigger } from "@/components/ui/popover"
import { ChevronDown } from "lucide-react"
import { type RefObject, useRef, useState } from "react"
import { useResizeObserver } from "usehooks-ts"
import { GuildShortcut, useGuildShortcuts } from "./GuildShortcut"
import MenuGuildsSelector from "./MenuGuildsSelector"

const SLOT_SIZE = 40
const SLOT_GAP = 8

interface Props {
  members: Member[]
  summary?: NotificationSummary
}

const GuildsSelector = ({ members, summary }: Props) => {
  const [open, setOpen] = useState(false)
  const { shortcuts, showSetup } = useGuildShortcuts(members)
  const fillerRef = useRef<HTMLDivElement>(null)
  const { width } = useResizeObserver({ ref: fillerRef as RefObject<HTMLDivElement>, box: "content-box" })

  const maxSlots = width === undefined ? 2 : Math.max(1, Math.floor((width + SLOT_GAP) / (SLOT_SIZE + SLOT_GAP)))
  const displayGuilds = shortcuts.slice(0, maxSlots)

  return (
    <nav
      aria-label="Your guilds"
      className="bg-background dark:bg-input/30 flex h-13 w-full shrink-0 items-center rounded-lg border shadow-xs"
    >
      <div ref={fillerRef} className="flex h-full min-w-0 flex-1 items-center gap-2 overflow-hidden px-1.5">
        {displayGuilds.map((guild, index) => (
          <GuildShortcut
            key={guild.guildId}
            member={guild}
            summary={summary}
            showName={index === 0 && members.length <= 2}
          />
        ))}
      </div>
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <Button type="button" className="group mr-1 ml-auto" variant="ghost" size="icon" aria-label="Your guilds">
            <ChevronDown className="text-muted-foreground size-5 transition group-data-[state=open]:rotate-180" />
          </Button>
        </PopoverTrigger>
        <MenuGuildsSelector
          members={shortcuts}
          showSetup={showSetup}
          summary={summary}
          onSelect={() => setOpen(false)}
        />
      </Popover>
    </nav>
  )
}

export default GuildsSelector
