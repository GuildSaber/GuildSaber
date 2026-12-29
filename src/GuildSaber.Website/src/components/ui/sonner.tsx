import {
  CircleCheckIcon,
  InfoIcon,
  Loader2Icon,
  OctagonXIcon,
  TriangleAlertIcon,
} from "lucide-react"
import { useTheme } from "next-themes"
import { Toaster as Sonner, type ToasterProps } from "sonner"
import { useMediaQuery } from "usehooks-ts"

const mobileOffset = {
  bottom:
    "var(--mobile-toast-bottom, calc(5.25rem + env(safe-area-inset-bottom)))",
}

const Toaster = ({ ...props }: ToasterProps) => {
  const { theme = "system" } = useTheme()
  const isDesktop = useMediaQuery("(min-width: 64rem)")

  return (
    <Sonner
      theme={theme as ToasterProps["theme"]}
      offset={isDesktop ? undefined : mobileOffset}
      mobileOffset={mobileOffset}
      className="toaster group [body:has([data-stacked-actions])_&]:[--mobile-toast-bottom:calc(8.25rem+max(0.75rem,env(safe-area-inset-bottom)))]"
      icons={{
        success: <CircleCheckIcon className="size-4" />,
        info: <InfoIcon className="size-4" />,
        warning: <TriangleAlertIcon className="size-4" />,
        error: <OctagonXIcon className="size-4" />,
        loading: <Loader2Icon className="size-4 animate-spin" />,
      }}
      style={
        {
          "--normal-bg": "var(--popover)",
          "--normal-text": "var(--popover-foreground)",
          "--normal-border": "var(--border)",
          "--border-radius": "var(--radius)",
        } as React.CSSProperties
      }
      {...props}
    />
  )
}

export { Toaster }
