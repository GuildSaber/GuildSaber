import { ChevronDown } from "lucide-react"
import { useRef, useState } from "react"
import { useMediaQuery } from "usehooks-ts"
import type { GuildContext } from "@/client"
import { buttonVariants } from "@/components/ui/button"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet"
import ContextChoices from "@/features/guilds/components/ContextSelector/ContextChoices"
import { cn } from "@/lib/utils"

export const contextMenuTriggerClass = cn(
  buttonVariants({ variant: "ghost", size: "sm" }),
  "group h-11 min-w-11 gap-1 text-muted-foreground tabular-nums aria-expanded:bg-accent aria-expanded:text-accent-foreground",
)

export const ContextMenuLabel = ({ count }: { count: number }) => (
  <>
    +{count}
    <ChevronDown
      aria-hidden="true"
      className="size-4 transition-transform group-aria-expanded:rotate-180"
    />
  </>
)

interface Props {
  contexts: GuildContext[]
  hiddenContexts: GuildContext[]
  selectedId: number
  onSelect: (id: number) => void
}

const ContextMenu = ({
  contexts,
  hiddenContexts,
  selectedId,
  onSelect,
}: Props) => {
  const isDesktop = useMediaQuery("(min-width: 64rem)")

  const [open, setOpen] = useState(false)

  const heading = useRef<HTMLHeadingElement>(null)

  const count = hiddenContexts.length
  const searchable = contexts.length >= 10

  const handleSelect = (id: number) => {
    setOpen(false)
    onSelect(id)
  }

  const trigger = (
    <button
      type="button"
      className={contextMenuTriggerClass}
      aria-label={`Show ${count} more ${count === 1 ? "context" : "contexts"}`}
    >
      <ContextMenuLabel count={count} />
    </button>
  )
  const choices = (
    <ContextChoices
      contexts={isDesktop ? hiddenContexts : contexts}
      selectedId={selectedId}
      searchable={searchable}
      onSelect={handleSelect}
    />
  )

  if (isDesktop) {
    return (
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>{trigger}</PopoverTrigger>
        <PopoverContent
          aria-label="More contexts"
          align="end"
          collisionPadding={12}
          className="flex max-h-[min(24rem,var(--radix-popover-content-available-height))] flex-col rounded-xl p-1.5"
        >
          <p className="px-3 py-1.5 text-xs font-medium text-muted-foreground">
            More contexts
          </p>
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
        className={cn(
          "max-h-[80dvh] gap-0 rounded-t-2xl px-2 pb-[max(0.75rem,env(safe-area-inset-bottom))] [&>button:last-child]:top-1.5 [&>button:last-child]:right-2 [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center",
          searchable && "h-[80dvh]",
        )}
        onOpenAutoFocus={(event) => {
          event.preventDefault()
          heading.current?.focus()
        }}
      >
        <SheetHeader className="px-3">
          <SheetTitle ref={heading} tabIndex={-1} className="outline-hidden">
            Switch context
          </SheetTitle>
        </SheetHeader>
        {choices}
      </SheetContent>
    </Sheet>
  )
}

export default ContextMenu
