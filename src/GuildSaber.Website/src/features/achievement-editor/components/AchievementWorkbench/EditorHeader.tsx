import { ArrowLeft, GitBranch, Medal, Route, Plus } from "lucide-react"
import { isDefined } from "remeda"
import type { AchievementView } from "@/features/achievement-editor/graph/achievementViews"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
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
          <ToggleGroup
            type="single"
            value={view}
            spacing={1}
            size="sm"
            onValueChange={(value) => {
              const mode = modes.find(({ id }) => id === value)

              if (mode) {
                onChange(mode.id)
              }
            }}
            className={cn(
              "min-w-0 rounded-lg border bg-card p-1 max-lg:flex-1",
              onReturnToLine && "max-lg:hidden",
            )}
            aria-label="Achievement view"
          >
            {modes.map(({ id, label, count, icon: Icon }) => (
              <ToggleGroupItem
                key={id}
                value={id}
                className="gap-1.5 px-2.5 text-xs text-muted-foreground hover:bg-secondary data-[state=on]:bg-secondary data-[state=on]:text-foreground max-[360px]:text-[11px] max-lg:h-10 max-lg:flex-auto max-sm:px-1"
              >
                <Icon className="max-sm:hidden lg:max-xl:hidden" />
                {label}
                {isDefined(count) && (
                  <Badge
                    variant="secondary"
                    className="px-1.5 py-0 text-[11px] tabular-nums max-[420px]:hidden lg:max-xl:hidden"
                  >
                    {count}
                  </Badge>
                )}
              </ToggleGroupItem>
            ))}
          </ToggleGroup>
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
