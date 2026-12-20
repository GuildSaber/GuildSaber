import type { GuildContext } from "@/client"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import ContextLabel from "@/features/guilds/components/ContextSelector/ContextLabel"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useSelectContext } from "@/features/guilds/hooks/useSelectContext"

interface Props {
  onSelect?: () => void
}

const ContextSelectorMobile = ({ onSelect }: Props) => {
  const { guild, context, isMapRoute } = useGuildRoute()
  const selectContext = useSelectContext()

  const handleValueChange = (value: string) => {
    onSelect?.()
    selectContext(Number(value))
  }

  if (!guild || !context) {
    return null
  }

  if (guild.contexts.length < 2 || isMapRoute) {
    return (
      <div className="flex min-h-12 items-center justify-between gap-2 rounded-lg border bg-background px-3 text-sm dark:bg-input/30">
        <span className="text-muted-foreground">Context</span>
        <ContextLabel context={context} />
      </div>
    )
  }

  return (
    <Select value={String(context.id)} onValueChange={handleValueChange}>
      <SelectTrigger
        aria-label="Switch context"
        className="h-12! w-full text-[15px] *:data-[slot=select-value]:min-w-0"
      >
        <SelectValue />
      </SelectTrigger>

      <SelectContent className="w-(--radix-select-trigger-width)">
        {guild.contexts.map((choice) => (
          <ContextOption key={choice.id} context={choice} />
        ))}
      </SelectContent>
    </Select>
  )
}

const ContextOption = ({ context }: { context: GuildContext }) => (
  <SelectItem
    value={String(context.id)}
    className="min-h-12 text-[15px] *:last:min-w-0 focus:bg-[#FF8C35]/9 data-[state=checked]:bg-[#FF8C35]/9 [&_svg]:text-orange-700 dark:[&_svg]:text-[#FFA666]"
  >
    <ContextLabel context={context} />
  </SelectItem>
)

export default ContextSelectorMobile
