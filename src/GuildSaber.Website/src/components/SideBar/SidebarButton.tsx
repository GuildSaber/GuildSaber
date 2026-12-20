import type { ComponentProps } from "react"
import { Button } from "@/components/ui/button"
import { cn } from "@/lib/utils"

const SidebarButton = ({
  className,
  ...props
}: ComponentProps<typeof Button>) => (
  <Button
    variant="ghost"
    className={cn(
      "h-11 min-w-0 justify-start gap-3 rounded-lg px-3 py-2 text-base font-normal",
      className,
    )}
    {...props}
  />
)

export default SidebarButton
