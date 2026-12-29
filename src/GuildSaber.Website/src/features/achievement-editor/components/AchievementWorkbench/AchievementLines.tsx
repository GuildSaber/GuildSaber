import {
  ChevronLeft,
  ChevronRight,
  Flag,
  GitBranch,
  Pencil,
  Plus,
  Route,
} from "lucide-react"
import type {
  GraphAchievement,
  GraphAchievementLine,
} from "@/features/achievement-editor/graph/graphLayout"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import {
  Empty,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@/components/ui/empty"
import {
  AchievementEmblem,
  LineEmblem,
} from "@/features/achievement-editor/components/AchievementEmblem"
import { CheckpointSelect } from "@/features/achievement-editor/components/CheckpointSelect"
import { useCheckpointNavigation } from "@/features/achievement-editor/hooks/useCheckpointNavigation"
import { formatCheckpointCount } from "@/features/achievement-editor/utils/achievementDisplay"
import { cn } from "@/lib/utils"

interface Props {
  lines: readonly GraphAchievementLine[]
  byId: ReadonlyMap<number, GraphAchievement>
  mainLineId: number | null
  editingLineId?: GraphAchievementLine["id"]
  selectedId?: number
  addedId?: number
  busy: boolean
  onEdit: (id: number, originLineId: GraphAchievementLine["id"]) => void
  onEditLine: (id: GraphAchievementLine["id"], focus?: "checkpoints") => void
  onViewGraph: (line: GraphAchievementLine) => void
  onCreate: () => void
}

export function AchievementLines({ lines, onCreate, ...props }: Props) {
  if (!lines.length) {
    return (
      <Empty className="h-full justify-center-safe overflow-y-auto">
        <EmptyHeader>
          <EmptyMedia
            variant="icon"
            className="bg-graph-line/10 text-graph-line"
          >
            <Route aria-hidden />
          </EmptyMedia>
          <EmptyTitle>No achievement lines yet</EmptyTitle>
          <EmptyDescription>
            Create a line to show a sequence of checkpoints on player profiles.
          </EmptyDescription>
        </EmptyHeader>
        <Button
          size="sm"
          className="max-lg:h-11"
          onClick={onCreate}
          disabled={props.busy}
        >
          <Plus /> New line
        </Button>
      </Empty>
    )
  }

  return (
    <div
      className="@container h-full divide-y overflow-y-auto overscroll-contain max-lg:has-aria-pressed:scroll-pb-18 max-lg:has-aria-pressed:pb-18"
      role="region"
      aria-label="Achievement lines"
    >
      {lines.map((line) => (
        <LineTrack key={line.id} {...props} line={line} />
      ))}
    </div>
  )
}

function LineTrack({
  line,
  byId,
  selectedId,
  addedId,
  editingLineId,
  mainLineId,
  busy,
  onEdit,
  onEditLine,
  onViewGraph,
}: Omit<Props, "lines" | "onCreate"> & { line: GraphAchievementLine }) {
  const checkpoints = line.achievementIds.flatMap((id) => byId.get(id) ?? [])
  const total = checkpoints.length
  const editing = line.id === editingLineId
  const selected = checkpoints.findIndex(({ id }) => id === selectedId)

  const { track, range, pageSize, measure, show, navigate, tabStop } =
    useCheckpointNavigation(total, selected, editing ? addedId : undefined)

  const editLabel = `Edit line “${line.name}”`

  return (
    <section
      className={cn(
        "px-3 pt-1.5 pb-2 @max-[25rem]:px-1",
        editing && "bg-accent/50",
      )}
      aria-label={line.name}
    >
      <header className="flex min-w-0 items-center gap-1">
        <Button
          type="button"
          variant="ghost"
          className="h-auto min-w-0 shrink p-1.5 text-left whitespace-normal has-[>svg]:px-1.5 max-lg:min-h-10 @max-[20rem]:gap-1"
          data-line-id={line.id}
          aria-pressed={editing}
          title={editLabel}
          aria-label={
            line.id === mainLineId ? `${editLabel}, main line` : editLabel
          }
          onClick={() => onEditLine(line.id)}
          disabled={busy}
        >
          <LineEmblem
            coverUrl={line.coverUrl}
            className="@max-[25rem]:hidden"
          />
          <span className="line-clamp-2 text-sm font-semibold wrap-anywhere @max-[20rem]:text-xs">
            {line.name}
          </span>
          {line.id === mainLineId && (
            <Flag
              className="size-3.5 shrink-0 fill-current text-primary"
              aria-label="Main line"
              role="img"
            >
              <title>Main line</title>
            </Flag>
          )}
          <Pencil
            className="size-3.5 shrink-0 text-muted-foreground"
            aria-hidden="true"
          />
        </Button>
        {total > 0 && (
          <>
            <Button
              type="button"
              variant="ghost"
              size="icon-sm"
              className="text-muted-foreground max-lg:size-10"
              disabled={busy}
              aria-label={`View prerequisites for ${line.name}`}
              title={`View prerequisites for ${line.name}`}
              onClick={() => onViewGraph(line)}
            >
              <GitBranch />
            </Button>
            {range.first === 0 && (range.last === 0 || range.last === total) ? (
              <span className="ml-auto pr-2 text-xs text-muted-foreground tabular-nums">
                {formatCheckpointCount(total)}
              </span>
            ) : (
              <ButtonGroup
                className="ml-auto shrink-0 items-center"
                aria-label={`Navigate ${line.name}`}
              >
                <Button
                  variant="ghost"
                  size="icon-sm"
                  className="max-lg:size-10 @max-[25rem]:hidden"
                  disabled={range.first === 0}
                  onClick={() => show(Math.max(0, range.first - pageSize))}
                  aria-label={`Previous checkpoints in ${line.name}`}
                >
                  <ChevronLeft />
                </Button>
                <CheckpointSelect
                  label={`Jump to checkpoint in ${line.name}`}
                  className="max-w-32 border-0 bg-transparent text-muted-foreground shadow-none hover:text-foreground @max-[25rem]:max-w-28 @max-[20rem]:max-w-24 dark:bg-transparent"
                  summary={`${range.first + 1}–${range.last} of ${total}`}
                  onJump={(index) => show(index, true)}
                  checkpoints={checkpoints}
                />
                <Button
                  variant="ghost"
                  size="icon-sm"
                  className="max-lg:size-10 @max-[25rem]:hidden"
                  disabled={range.last >= total}
                  onClick={() => show(range.last)}
                  aria-label={`Next checkpoints in ${line.name}`}
                >
                  <ChevronRight />
                </Button>
              </ButtonGroup>
            )}
          </>
        )}
      </header>
      {total === 0 ? (
        <Button
          variant="outline"
          className="m-2 max-lg:min-h-10"
          size="sm"
          disabled={busy}
          onClick={() => onEditLine(line.id, "checkpoints")}
        >
          <Plus />
          Add first checkpoint
        </Button>
      ) : (
        <ol
          className="relative flex snap-x snap-proximity [scrollbar-width:thin] [scrollbar-color:var(--border)_transparent] overflow-x-auto overscroll-x-contain py-1 hover:[scrollbar-color:var(--muted-foreground)_transparent] motion-safe:scroll-smooth @max-[25rem]:snap-mandatory"
          ref={track}
          onScroll={measure}
          aria-label={`Checkpoints in ${line.name}`}
        >
          {checkpoints.map((achievement, index) => {
            const label = [
              `${line.name}, checkpoint ${index + 1} of ${total}`,
              achievement.name,
              achievement.requirementLabel,
              achievement.hidden && "Hidden until earned",
              achievement.excludeFromRankedMaps && "Hidden on ranked maps",
            ]
              .filter(Boolean)
              .join(", ")

            return (
              <li
                key={achievement.id}
                className="relative w-[calc(100%/var(--columns,3))] flex-none snap-start"
              >
                {index > 0 && (
                  <span
                    aria-hidden
                    className="pointer-events-none absolute top-7 right-[calc(50%+1.75rem)] flex h-0.5 w-[calc(100%-3.5rem)] items-center justify-center bg-graph-line/50"
                  >
                    <ChevronRight className="size-4 text-graph-line" />
                  </span>
                )}
                <Button
                  type="button"
                  variant="ghost"
                  className="mx-0.5 h-auto w-[calc(100%-4px)] flex-col gap-0 rounded-lg px-1 pt-2 pb-1 whitespace-normal focus-visible:ring-inset aria-pressed:bg-primary/10 aria-pressed:ring-1 aria-pressed:ring-primary/50"
                  data-achievement-id={achievement.id}
                  aria-pressed={index === selected}
                  title={label}
                  aria-label={label}
                  disabled={busy}
                  tabIndex={index === tabStop ? 0 : -1}
                  onKeyDown={(event) => navigate(event, index)}
                  onClick={() => onEdit(achievement.id, line.id)}
                >
                  <AchievementEmblem achievement={achievement} />
                  <span className="mt-1.5 line-clamp-2 w-full text-xs font-medium wrap-anywhere">
                    {achievement.name}
                  </span>
                  <span className="block w-full truncate text-[11px] text-muted-foreground">
                    {achievement.badgeLabel}
                  </span>
                </Button>
              </li>
            )
          })}
        </ol>
      )}
    </section>
  )
}
