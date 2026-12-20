import { ChevronDown } from "lucide-react"
import { type RefObject, useRef, useState } from "react"
import { useResizeObserver } from "usehooks-ts"
import type { Member } from "@/client"
import { Popover, PopoverTrigger } from "@/components/ui/popover"
import { Separator } from "@/components/ui/separator"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import GuildShortcut from "@/features/guilds/components/GuildSelector/GuildShortcut"
import MenuGuildsSelector from "@/features/guilds/components/GuildSelector/MenuGuildsSelector"
import { useGuildShortcuts } from "@/features/guilds/hooks/useGuildShortcuts"

// Size-10 shortcuts with gap-2 between them, in pixels.
const SLOT_SIZE = 40
const SLOT_GAP = 8

interface Props {
  members: Member[]
}

const GuildsSelector = ({ members }: Props) => {
  const { shortcuts, selected } = useGuildShortcuts(members)
  const [open, setOpen] = useState(false)

  const shortcutsRef = useRef<HTMLDivElement>(null)
  const { width } = useResizeObserver({
    ref: shortcutsRef as RefObject<HTMLDivElement>,
    box: "content-box",
  })

  const maxSlots =
    width === undefined
      ? 2
      : Math.max(0, Math.floor((width + SLOT_GAP) / (SLOT_SIZE + SLOT_GAP)))
  const visibleShortcuts = shortcuts.slice(0, maxSlots)
  const emptySlots = maxSlots - visibleShortcuts.length

  const close = () => setOpen(false)

  return (
    <nav
      aria-label="Your guilds"
      className="flex h-12 w-full shrink-0 items-center rounded-lg border bg-background shadow-xs dark:bg-input/30"
    >
      {shortcuts.length > 2 && selected && (
        <div className="flex h-full shrink-0 items-center gap-2 p-1">
          <GuildAvatar
            guildId={selected.guildId}
            name={selected.name}
            className="size-9"
          />
          <Separator orientation="vertical" className="bg-input" />
        </div>
      )}

      <div
        ref={shortcutsRef}
        className="flex h-full min-w-0 flex-1 items-center gap-2 overflow-hidden p-1"
      >
        {Array.from({ length: emptySlots }, (_, index) => (
          <div
            key={index}
            aria-hidden
            className="size-10 shrink-0 rounded-lg border border-input bg-background/40"
          />
        ))}

        {visibleShortcuts.map((shortcut) => (
          <GuildShortcut key={shortcut.guildId} shortcut={shortcut} />
        ))}
      </div>

      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>
          <button
            type="button"
            className="group my-1 mr-1 ml-auto flex size-10 shrink-0 items-center justify-center"
            aria-label="Your guilds"
          >
            <ChevronDown className="size-6 text-muted-foreground transition group-data-[state=open]:rotate-180" />
          </button>
        </PopoverTrigger>

        <MenuGuildsSelector shortcuts={shortcuts} onSelect={close} />
      </Popover>
    </nav>
  )
}

export default GuildsSelector
