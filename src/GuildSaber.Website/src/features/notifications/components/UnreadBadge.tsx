import { unreadLabel } from "@/features/notifications/utils/display"
import { cn } from "@/lib/utils"

interface Props {
  count: number
  floating?: boolean
}

export const UnreadBadge = ({ count, floating = false }: Props) => {
  if (count < 1) {
    return null
  }

  return (
    <span
      className={cn(
        "bg-primary text-primary-foreground inline-flex min-h-5 min-w-5 shrink-0 items-center justify-center rounded-full px-1 text-[11px] leading-none font-semibold tabular-nums",
        floating && "ring-background pointer-events-none absolute -top-1 -right-1 min-h-4 min-w-4 text-[10px] ring-2",
      )}
    >
      <span aria-hidden="true">{count > 99 ? "99+" : count}</span>
      <span className="sr-only">{unreadLabel(count)}</span>
    </span>
  )
}
