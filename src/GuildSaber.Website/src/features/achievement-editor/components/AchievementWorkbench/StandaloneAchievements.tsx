import { Button } from "@/components/ui/button"
import { Select, SelectContent, SelectItem, SelectTrigger } from "@/components/ui/select"
import { AchievementEmblem } from "@/features/achievement-editor/components/AchievementEmblem"
import type { GraphAchievement, GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import { byName, requirementNames } from "@/features/achievement-editor/utils/achievementDisplay"
import { cn } from "@/lib/utils"
import { GitBranch, ListPlus, Plus } from "lucide-react"

interface Props {
  achievements: readonly GraphAchievement[]
  lines: readonly GraphAchievementLine[]
  selectedId?: number
  busy: boolean
  onEdit: (id: number) => void
  onViewPrerequisites: (id: number) => void
  onAddToLine: (achievementId: number, lineId?: number) => void
  onCreate?: () => void
}

const groups = [...Object.entries(requirementNames), [undefined, "Other achievements"]] as const

const prerequisites = ({ prerequisiteGroups }: GraphAchievement) => {
  if (!prerequisiteGroups.length) {
    return null
  }

  if (prerequisiteGroups.length > 1) {
    return `${prerequisiteGroups.length} prerequisite groups`
  }

  const [{ requiredCount, achievementIds }] = prerequisiteGroups
  const total = achievementIds.length
  const count = Number(requiredCount) === total ? total : `${requiredCount} of ${total}`

  return `${count} ${total === 1 ? "prerequisite" : "prerequisites"}`
}

const AchievementRow = ({
  achievement,
  lines,
  selectedId,
  busy,
  onEdit,
  onViewPrerequisites,
  onAddToLine,
}: Omit<Props, "achievements" | "onCreate"> & { achievement: GraphAchievement }) => {
  const { id, name, nameQualifier, requirementLabel } = achievement
  const label = nameQualifier ? `${name} · ${nameQualifier}` : name
  const prerequisite = prerequisites(achievement)
  const requirement =
    achievement.requirementType === "Milestone" ? !prerequisite && "No prerequisites" : requirementLabel

  return (
    <li className={cn("flex items-center gap-1 pr-2 max-lg:pr-6 @lg:pr-4", selectedId === id && "bg-primary/10")}>
      <Button
        type="button"
        variant="ghost"
        data-achievement-id={id}
        aria-pressed={selectedId === id}
        disabled={busy}
        onClick={() => onEdit(id)}
        className="h-auto min-w-0 flex-1 justify-start gap-3 rounded-none px-3 py-2.5 text-left font-normal whitespace-normal focus-visible:ring-inset @lg:px-5"
      >
        <AchievementEmblem achievement={achievement} />
        <span className="text-muted-foreground grid min-w-0 flex-1 gap-x-4 gap-y-0.5 text-xs wrap-anywhere @2xl:grid-cols-[1.25fr_1fr] @2xl:items-center">
          <span className="text-foreground text-sm font-medium">
            <span className="sr-only">Edit </span>
            {name}
            {nameQualifier && (
              <span className="text-muted-foreground ml-1.5 text-xs font-normal"> {nameQualifier}</span>
            )}
          </span>
          {requirement && <span title={requirementLabel}>{requirement}</span>}
          {prerequisite && <span className="@xl:hidden">{prerequisite}</span>}
        </span>
      </Button>
      {prerequisite && (
        <Button
          type="button"
          variant="ghost"
          size="sm"
          className="text-muted-foreground h-10 text-xs @max-xl:w-10 @max-xl:px-0"
          disabled={busy}
          onClick={() => onViewPrerequisites(id)}
          title={`View prerequisites for ${label}`}
          aria-label={`View prerequisites for ${label}, ${prerequisite}`}
        >
          <GitBranch aria-hidden className="size-3.5" />
          <span className="hidden @xl:inline">{prerequisite}</span>
        </Button>
      )}
      <Select
        value=""
        disabled={busy}
        onValueChange={(value) => onAddToLine(id, value === "new" ? undefined : Number(value))}
      >
        <SelectTrigger
          aria-label={`Add to line · ${label}`}
          title="Add to line"
          className="text-muted-foreground hover:bg-accent hover:text-accent-foreground shrink-0 cursor-pointer border-0 text-xs shadow-none data-[size=default]:h-10 @max-sm:w-10 @max-sm:justify-center @max-sm:px-0 dark:bg-transparent @max-sm:[&>svg:last-child]:hidden"
        >
          <ListPlus aria-hidden className="size-4 @sm:hidden" />
          <span className="hidden @sm:inline">Add to line</span>
        </SelectTrigger>
        <SelectContent align="end" collisionPadding={8} className="w-72 max-w-[calc(100vw-1rem)]">
          <SelectItem value="new" className="min-h-10 cursor-pointer font-medium">
            <Plus aria-hidden /> New line
          </SelectItem>
          {lines.map((line) => (
            <SelectItem
              key={line.id}
              value={String(line.id)}
              textValue={line.name}
              className="min-h-10 cursor-pointer [&>span]:w-full"
            >
              <span className="min-w-0 flex-1 wrap-anywhere">{line.name}</span>
              <span className="text-muted-foreground text-xs tabular-nums">
                {line.achievementIds.length} {line.achievementIds.length === 1 ? "checkpoint" : "checkpoints"}
              </span>
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </li>
  )
}

export const StandaloneAchievements = ({ achievements, lines, onCreate, ...props }: Props) => {
  const savedLines = lines.filter(({ id }) => id !== "draft").sort(byName)

  return (
    <div className="achievement-editor-list @container relative h-full min-h-0 min-w-0 scroll-pt-10 overflow-y-auto overscroll-contain">
      {!achievements.length && (
        <div className="flex min-h-full flex-col items-center justify-center gap-3 p-5 text-center">
          <h2 className="text-sm font-semibold">No standalone achievements</h2>
          <p className="text-muted-foreground max-w-xs text-sm">
            Achievements appear here until you add them to a line.
          </p>
          {onCreate && (
            <Button type="button" size="sm" className="max-lg:h-11" onClick={onCreate} disabled={props.busy}>
              <Plus aria-hidden /> New achievement
            </Button>
          )}
        </div>
      )}
      {groups.map(([type, label]) => {
        const items = achievements.filter((achievement) => achievement.requirementType === type).sort(byName)

        if (!items.length) {
          return null
        }

        return (
          <section key={label}>
            <h2 className="bg-background sticky top-0 z-10 flex items-center gap-2 border-b px-3 py-2.5 text-sm font-semibold @lg:px-5">
              {label}
              <span className="text-muted-foreground text-xs font-normal tabular-nums">{items.length}</span>
            </h2>
            <ul className="divide-y">
              {items.map((achievement) => (
                <AchievementRow key={achievement.id} achievement={achievement} lines={savedLines} {...props} />
              ))}
            </ul>
          </section>
        )
      })}
    </div>
  )
}
