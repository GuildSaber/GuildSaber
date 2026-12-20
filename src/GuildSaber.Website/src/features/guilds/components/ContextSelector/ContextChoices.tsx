import { Check } from "lucide-react"
import type { GuildContext } from "@/client"
import ContextIcon from "@/features/guilds/components/ContextSelector/ContextIcon"
import {
  contextName,
  useGuildRoute,
} from "@/features/guilds/hooks/useGuildRoute"
import { useSelectContext } from "@/features/guilds/hooks/useSelectContext"
import { cn } from "@/lib/utils"

interface Props {
  onSelect?: () => void
}

const ContextChoices = ({ onSelect }: Props) => {
  const { contextId, guild } = useGuildRoute()
  const selectContext = useSelectContext()

  const handleSelect = (id?: number) => () => {
    onSelect?.()
    selectContext(id)
  }

  return (
    <div role="radiogroup" aria-label="Context" className="flex flex-col gap-1">
      {guild?.contexts.map((context) => (
        <ContextChoice
          key={context.id}
          context={context}
          selected={context.id === contextId}
          onClick={handleSelect(context.id)}
        />
      ))}
    </div>
  )
}

interface ContextChoiceProps {
  context: GuildContext
  selected: boolean
  onClick: () => void
}

const ContextChoice = ({ context, selected, onClick }: ContextChoiceProps) => (
  <button
    type="button"
    role="radio"
    aria-checked={selected}
    onClick={onClick}
    className={cn(
      "flex min-h-12 w-full items-start gap-2 rounded-lg px-3 py-2 text-left outline-hidden focus-visible:ring-2 focus-visible:ring-ring lg:min-h-0",
      selected ? "bg-[#FF8C35]/9" : "hover:bg-[#FF8C35]/5",
    )}
  >
    <ContextIcon
      context={context}
      className={cn(
        "mt-0.5 size-4 shrink-0",
        selected && "text-orange-700 dark:text-[#FFA666]",
      )}
    />

    <span className="min-w-0 flex-1">
      <span
        className={cn(
          "block text-[15px] font-medium wrap-anywhere lg:text-sm",
          selected && "text-orange-700 dark:text-[#FFA666]",
        )}
      >
        {contextName(context)}
      </span>

      {context.info?.description && (
        <span className="block text-xs text-muted-foreground">
          {context.info.description}
        </span>
      )}
    </span>

    <Check
      aria-hidden="true"
      className={cn(
        "mt-0.5 size-4 shrink-0 text-orange-700 dark:text-[#FFA666]",
        !selected && "invisible",
      )}
    />
  </button>
)

export default ContextChoices
