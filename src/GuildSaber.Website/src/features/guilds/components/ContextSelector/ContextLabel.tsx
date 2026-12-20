import type { GuildContext } from "@/client"
import ContextIcon from "@/features/guilds/components/ContextSelector/ContextIcon"
import { contextName } from "@/features/guilds/hooks/useGuildRoute"
import { cn } from "@/lib/utils"

interface Props {
  context: GuildContext
  className?: string
}

const ContextLabel = ({ context, className }: Props) => (
  <span
    title={contextName(context)}
    className={cn(
      "inline-flex min-w-0 items-center gap-1.5 text-orange-700 dark:text-[#FFA666]",
      className,
    )}
  >
    <ContextIcon context={context} className="size-4 shrink-0" />
    <span className="truncate">{contextName(context)}</span>
  </span>
)

export default ContextLabel
