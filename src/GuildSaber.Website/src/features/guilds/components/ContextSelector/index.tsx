import { ChevronDown } from "lucide-react"
import { useState } from "react"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import ContextChoices from "@/features/guilds/components/ContextSelector/ContextChoices"
import ContextLabel from "@/features/guilds/components/ContextSelector/ContextLabel"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"

const ContextSelector = () => {
  const { guild, context, isMapRoute } = useGuildRoute()
  const [open, setOpen] = useState(false)

  const close = () => setOpen(false)

  if (!guild || !context) {
    return null
  }

  if (guild.contexts.length < 2 || isMapRoute) {
    return (
      <div className="flex h-11 shrink-0 items-center rounded-lg border bg-background px-3 shadow-xs dark:bg-input/30">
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
          className="group flex h-11 w-full shrink-0 items-center gap-2 rounded-lg border bg-background px-3 shadow-xs outline-hidden focus-visible:ring-2 focus-visible:ring-ring dark:bg-input/30"
        >
          <ContextLabel
            context={context}
            className="flex-1 text-sm font-medium"
          />
          <ChevronDown className="size-4 shrink-0 text-muted-foreground transition group-data-[state=open]:rotate-180" />
        </button>
      </PopoverTrigger>

      <PopoverContent
        align="start"
        className="w-(--radix-popover-trigger-width) p-1"
      >
        <p className="px-3 py-1.5 text-xs text-muted-foreground">
          Switch context
        </p>

        <ContextChoices onSelect={close} />
      </PopoverContent>
    </Popover>
  )
}

export default ContextSelector
