import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import ContextChoices from "@/features/guilds/components/ContextSelector/ContextChoices"
import ContextLabel from "@/features/guilds/components/ContextSelector/ContextLabel"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { ChevronDown } from "lucide-react"
import { useState } from "react"

const ContextSelector = () => {
  const { guild, context, isMapRoute } = useGuildRoute()
  const [open, setOpen] = useState(false)

  const close = () => setOpen(false)

  if (!guild || !context) {
    return null
  }

  if (guild.contexts.length < 2 || isMapRoute) {
    return (
      <div className="bg-background dark:bg-input/30 flex h-11 shrink-0 items-center rounded-lg border px-3 shadow-xs">
        <ContextLabel context={context} className="text-sm font-medium" />
      </div>
    )
  }

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <button
          type="button"
          aria-label="Switch context"
          className="group bg-background dark:bg-input/30 focus-visible:ring-ring flex h-11 w-full shrink-0 items-center gap-2 rounded-lg border px-3 shadow-xs outline-hidden focus-visible:ring-2"
        >
          <ContextLabel context={context} className="flex-1 text-sm font-medium" />
          <ChevronDown className="text-muted-foreground size-4 shrink-0 transition group-data-[state=open]:rotate-180" />
        </button>
      </PopoverTrigger>

      <PopoverContent align="start" className="w-(--radix-popover-trigger-width) p-1">
        <p className="text-muted-foreground px-3 py-1.5 text-xs">Switch context</p>

        <ContextChoices onSelect={close} />
      </PopoverContent>
    </Popover>
  )
}

export default ContextSelector
