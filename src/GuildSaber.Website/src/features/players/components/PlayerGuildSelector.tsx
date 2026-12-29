import { Check, ChevronDown } from "lucide-react"
import { useRef, useState } from "react"
import { useMediaQuery } from "usehooks-ts"
import type { Member } from "@/client"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import {
  Sheet,
  SheetContent,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import { cn } from "@/lib/utils"
import { displayName } from "@/utils/displayName"

interface Props {
  members: Member[]
  selectedId: number
  compact?: boolean
  onSelect: (guildId: number) => void
}

const guildName = (member: Member) =>
  displayName(member.guildName, `Guild #${member.guildId}`)

const GuildChoices = ({ members, selectedId, onSelect }: Props) => {
  const [search, setSearch] = useState("")

  const query = search.trim().toLowerCase()
  const results = members.filter((member) =>
    guildName(member).toLowerCase().includes(query),
  )

  return (
    <>
      {members.length >= 10 && (
        <Input
          type="search"
          placeholder="Search guilds"
          aria-label="Search guilds"
          className="mb-2 shrink-0 max-lg:min-h-11 max-lg:text-base"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />
      )}
      <div className="min-h-0 overflow-y-auto overscroll-contain p-1">
        {results.map((member) => (
          <Button
            key={member.guildId}
            variant="ghost"
            aria-pressed={member.guildId === selectedId}
            className="h-auto min-h-12 w-full justify-start px-2 text-left whitespace-normal aria-pressed:bg-accent lg:min-h-10"
            onClick={() => onSelect(member.guildId)}
          >
            <GuildAvatar
              guildId={member.guildId}
              name={member.guildName}
              className="size-7"
            />
            <span className="min-w-0 flex-1 wrap-anywhere">
              {guildName(member)}
            </span>
            {member.guildId === selectedId && <Check aria-hidden />}
          </Button>
        ))}
        {!results.length && (
          <p role="status" className="p-3 text-sm text-muted-foreground">
            No matching guilds.
          </p>
        )}
      </div>
    </>
  )
}

const PlayerGuildSelector = ({
  members,
  selectedId,
  compact,
  onSelect,
}: Props) => {
  const [open, setOpen] = useState(false)

  const heading = useRef<HTMLHeadingElement>(null)
  const isDesktop = useMediaQuery("(min-width: 64rem)")

  const selected = members.find((member) => member.guildId === selectedId)
  const name = selected ? guildName(selected) : `Guild #${selectedId}`

  const label = (
    <>
      <GuildAvatar guildId={selectedId} name={name} className="size-7" />
      <span className={cn("truncate", compact && "max-sm:sr-only")}>
        {name}
      </span>
    </>
  )

  if (members.length === 1) {
    return (
      <div
        title={name}
        className={cn(
          "flex min-w-0 items-center gap-2 text-sm font-medium",
          compact && "max-w-[40%]",
        )}
      >
        {label}
      </div>
    )
  }

  const handleSelect = (guildId: number) => {
    setOpen(false)

    if (guildId !== selectedId) {
      onSelect(guildId)
    }
  }

  const trigger = (
    <Button
      variant="ghost"
      aria-label={`Switch guild, currently ${name}`}
      className={cn(
        "group h-11 min-w-0 shrink rounded-lg has-[>svg]:px-2 aria-expanded:bg-accent",
        compact && "max-w-[40%]",
      )}
    >
      {label}
      <ChevronDown
        aria-hidden
        className="transition-transform group-aria-expanded:rotate-180"
      />
    </Button>
  )
  const choices = (
    <GuildChoices
      members={members}
      selectedId={selectedId}
      onSelect={handleSelect}
    />
  )

  if (isDesktop) {
    return (
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>{trigger}</PopoverTrigger>
        <PopoverContent
          align="start"
          aria-label="Switch guild"
          collisionPadding={12}
          className="flex max-h-[min(24rem,var(--radix-popover-content-available-height))] flex-col rounded-xl p-1.5"
        >
          {choices}
        </PopoverContent>
      </Popover>
    )
  }

  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>{trigger}</SheetTrigger>
      <SheetContent
        side="bottom"
        aria-describedby={undefined}
        className="max-h-[80dvh] gap-0 rounded-t-2xl px-2 pb-[max(0.75rem,env(safe-area-inset-bottom))] has-[input]:h-[80dvh] [&>button:last-child]:top-1.5 [&>button:last-child]:right-2 [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center"
        onOpenAutoFocus={(event) => {
          event.preventDefault()
          heading.current?.focus()
        }}
      >
        <SheetTitle ref={heading} tabIndex={-1} className="p-4 outline-hidden">
          Switch guild
        </SheetTitle>
        {choices}
      </SheetContent>
    </Sheet>
  )
}

export default PlayerGuildSelector
