import { ArrowLeft, GitBranch, Medal, Route, Plus } from "lucide-react"
import type { AchievementView } from "@/features/achievement-editor/graph/achievementViews"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import { cn } from "@/lib/utils"

interface Props {
  view: AchievementView
  lineCount: number
  standaloneCount: number
  busy: boolean
  picking: boolean
  hideOnMobile: boolean
  onChange: (view: AchievementView) => void
  onReturnToLine?: () => void
  onCreate?: () => void
}

export function EditorHeader({
  view,
  lineCount,
  standaloneCount,
  busy,
  picking,
  hideOnMobile,
  onChange,
  onReturnToLine,
  onCreate,
}: Props) {
  const modes = [
    { id: "lines", label: "Lines", icon: Route, count: lineCount },
    {
      id: "standalone",
      label: "Standalone",
      icon: Medal,
      count: standaloneCount,
    },
    {
      id: "prerequisites",
      label: "Prerequisites",
      icon: GitBranch,
      count: undefined,
    },
  ] as const

  const empty =
    (view === "lines" && !lineCount) ||
    (view === "standalone" && !standaloneCount)
  const createLabel = view === "lines" ? "New line" : "New achievement"

  return (
    <header
      className={cn(
        "flex shrink-0 flex-wrap items-center justify-between gap-2 max-lg:order-1",
        hideOnMobile && "max-lg:hidden",
      )}
    >
      <h1 className="text-xl font-semibold tracking-tight max-lg:sr-only xl:text-2xl">
        Achievement editor
      </h1>
      {!picking && (
        <div className="flex items-center gap-2 max-lg:w-full">
          {onReturnToLine && (
            <Button
              variant="outline"
              className="h-10 lg:hidden"
              onClick={onReturnToLine}
            >
              <ArrowLeft /> Back to line editor
            </Button>
          )}
          <ButtonGroup
            className={cn(
              "min-w-0 items-center rounded-lg border bg-muted p-1 max-lg:flex-1",
              onReturnToLine && "max-lg:hidden",
            )}
            aria-label="Achievement view"
          >
            {modes.map(({ id, label, count, icon: Icon }) => (
              <Button
                key={id}
                type="button"
                size="sm"
                variant="ghost"
                className={cn(
                  "min-w-0 gap-1.5 px-2.5 text-xs max-lg:h-10 max-lg:flex-auto max-sm:px-1 max-sm:has-[>svg]:px-1",
                  view === id
                    ? "bg-accent text-accent-foreground dark:hover:bg-accent"
                    : "text-muted-foreground hover:bg-card dark:hover:bg-card",
                )}
                aria-pressed={view === id}
                onClick={() => onChange(id)}
              >
                <Icon className="max-sm:hidden lg:max-xl:hidden" />
                {label}
                {count !== undefined && (
                  <span className="text-[11px] tabular-nums max-[380px]:hidden lg:max-xl:hidden">
                    {count}
                  </span>
                )}
              </Button>
            ))}
          </ButtonGroup>
          {!empty && onCreate && (
            <Button
              type="button"
              size="sm"
              aria-label={createLabel}
              title={createLabel}
              className={cn(
                "max-lg:size-11",
                onReturnToLine && "max-lg:hidden",
              )}
              disabled={busy}
              onClick={onCreate}
            >
              <Plus />
              <span className="max-lg:hidden">{createLabel}</span>
            </Button>
          )}
        </div>
      )}
    </header>
  )
}
