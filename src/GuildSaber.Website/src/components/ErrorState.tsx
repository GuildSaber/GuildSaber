import { useNavigate } from "@tanstack/react-router"
import {
  Home,
  RefreshCw,
  SearchX,
  ServerCrash,
  type LucideIcon,
} from "lucide-react"
import { capitalize } from "remeda"
import { Button } from "@/components/ui/button"
import { ApiError } from "@/lib/apiError"
import { cn } from "@/lib/utils"

const variants = {
  error: { container: "bg-destructive/10", icon: "text-destructive" },
  warning: { container: "bg-amber-500/10", icon: "text-amber-500" },
  info: { container: "bg-primary/10", icon: "text-primary" },
  muted: { container: "bg-muted", icon: "text-muted-foreground" },
} as const

interface Action {
  label: string
  icon?: LucideIcon
  onClick: () => void
  variant?:
    | "default"
    | "outline"
    | "destructive"
    | "secondary"
    | "ghost"
    | "link"
}

interface Props {
  icon?: LucideIcon
  variant?: keyof typeof variants
  title?: string
  description?: string
  actions?: Action[]
  showDefaultActions?: boolean
  className?: string
}

const ErrorState = ({
  icon: Icon = ServerCrash,
  variant = "error",
  title = "Oops! Something went wrong",
  description = "We encountered an unexpected error. Please try again or return to the home page.",
  actions,
  showDefaultActions = true,
  className,
}: Props) => {
  const navigate = useNavigate()

  const styles = variants[variant]

  const defaultActions: Action[] = [
    {
      label: "Try again",
      icon: RefreshCw,
      onClick: () => window.location.reload(),
      variant: "outline",
    },
    {
      label: "Go home",
      icon: Home,
      onClick: () => void navigate({ to: "/" }),
      variant: "default",
    },
  ]

  const displayActions = actions ?? (showDefaultActions ? defaultActions : [])

  return (
    <div
      className={cn(
        "flex min-w-0 flex-1 flex-col items-center justify-center gap-6 px-4 py-8 sm:px-8",
        className,
      )}
    >
      <div
        className={cn(
          "flex size-24 items-center justify-center rounded-full",
          styles.container,
        )}
      >
        <Icon className={cn("size-12", styles.icon)} />
      </div>

      <div className="max-w-full text-center text-balance wrap-anywhere">
        <h1 className="mb-2 text-2xl font-bold text-foreground">{title}</h1>
        <p className="mx-auto max-w-sm text-muted-foreground">{description}</p>
      </div>

      {displayActions.length > 0 && (
        <div className="flex flex-wrap justify-center gap-3">
          {displayActions.map((action) => (
            <Button
              key={action.label}
              variant={action.variant ?? "default"}
              className="max-lg:min-h-11"
              onClick={action.onClick}
            >
              {action.icon && <action.icon className="size-4" />}
              {action.label}
            </Button>
          ))}
        </div>
      )}
    </div>
  )
}

interface ResourceErrorProps {
  resource: "guild" | "map"
  error: Error | null
  retry: () => Promise<unknown>
}

export const ResourceError = ({
  resource,
  error,
  retry,
}: ResourceErrorProps) => {
  if (error instanceof ApiError && error.status === 404) {
    return (
      <ErrorState
        icon={SearchX}
        title={`${capitalize(resource)} not found`}
        variant="warning"
        description={`The ${resource} you're looking for doesn't exist or has been removed.`}
      />
    )
  }

  return (
    <ErrorState
      title={`Could not load ${resource}`}
      description="Check your connection or try again in a moment."
      actions={[
        { label: "Try again", icon: RefreshCw, onClick: () => void retry() },
      ]}
    />
  )
}

export default ErrorState
