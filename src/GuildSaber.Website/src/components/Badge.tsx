import React from "react"
import { cn } from "@/lib/utils"

interface BadgeProps {
  className?: string
  style?: React.CSSProperties
  children: React.ReactNode
}

export const Badge = React.forwardRef<HTMLDivElement, BadgeProps>(
  ({ children, className, style }, ref) => (
    <div
      ref={ref}
      style={style}
      className={cn(
        "flex items-center gap-1 rounded border border-input px-1.5 py-0.5 text-sm md:px-2 md:py-1",
        className,
      )}
    >
      {children}
    </div>
  ),
)

Badge.displayName = "Badge"
