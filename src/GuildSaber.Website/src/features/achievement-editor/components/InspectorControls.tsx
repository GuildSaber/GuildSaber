import {
  CircleAlert,
  Crosshair,
  LoaderCircle,
  Plus,
  Save,
  Search,
  Trash2,
  X,
} from "lucide-react"
import { useId, useState, type ComponentProps, type ReactNode } from "react"
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from "@/components/ui/alert-dialog"
import { Button, buttonVariants } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import { cn } from "@/lib/utils"

interface InspectorHeaderProps {
  title: string
  icon: ReactNode
  id?: number
  dirty: boolean
  busy: boolean
  onClose: () => void
  children?: ReactNode
}

export function InspectorHeader({
  title,
  icon,
  id,
  dirty,
  busy,
  onClose,
  children,
}: InspectorHeaderProps) {
  return (
    <header className="flex items-center gap-2 border-b py-2 pr-2 pl-4">
      <span className="shrink-0 text-primary" aria-hidden>
        {icon}
      </span>
      <h2
        className="min-w-0 flex-1 truncate text-sm font-semibold"
        title={title}
      >
        {title}
      </h2>
      {id !== undefined && (
        <span className="text-xs text-muted-foreground tabular-nums">
          #{id}
        </span>
      )}
      {dirty && (
        <span
          className="size-2 shrink-0 rounded-full bg-amber-500"
          title="Unsaved changes"
        >
          <span className="sr-only">Unsaved changes</span>
        </span>
      )}
      {children}
      <Button
        type="button"
        variant="ghost"
        size="icon-sm"
        className="max-lg:size-10"
        aria-label="Close inspector"
        disabled={busy}
        onClick={onClose}
      >
        <X />
      </Button>
    </header>
  )
}

interface InspectorFieldProps {
  label: string
  hint?: string
  children: (control: { id: string; "aria-describedby"?: string }) => ReactNode
}

export const InspectorField = ({
  label,
  hint,
  children,
}: InspectorFieldProps) => {
  const id = useId()
  const hintId = hint ? `${id}-hint` : undefined

  return (
    <div className="flex min-w-0 flex-col gap-1.5">
      <Label htmlFor={id} className="text-xs">
        {label}
      </Label>
      {children({ id, "aria-describedby": hintId })}
      {hint && (
        <p
          id={hintId}
          className="text-xs leading-relaxed text-muted-foreground"
        >
          {hint}
        </p>
      )}
    </div>
  )
}

export const InspectorSelect = ({
  className,
  ...props
}: ComponentProps<"select">) => (
  <select
    {...props}
    className={cn(
      "h-9 w-full min-w-0 rounded-md border border-input bg-background px-2.5 text-sm outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:opacity-60",
      className,
    )}
  />
)

export interface Choice {
  id: number
  name: string
  color?: string
  detail?: string
}

export type GraphPick = (
  | { kind: "prerequisite"; groupKey: string }
  | { kind: "checkpoint" }
) & {
  ids: number[]
  onChange: (ids: number[]) => void
}

interface ChoicePickerProps {
  label: string
  searchLabel: string
  choices: readonly Choice[]
  onChoose: (id: number) => void
}

export function AchievementPicker({
  onPickFromGraph,
  ...props
}: ChoicePickerProps & { onPickFromGraph: () => void }) {
  return (
    <div className="flex flex-wrap gap-1">
      {props.choices.length > 0 && (
        <div className="flex-1">
          <ChoicePicker {...props} />
        </div>
      )}
      <Button
        type="button"
        size="sm"
        variant="ghost"
        className="text-xs has-[>svg]:px-2"
        aria-label="Pick from graph"
        title="Pick from graph"
        onClick={onPickFromGraph}
      >
        <Crosshair /> Graph
      </Button>
    </div>
  )
}

export const ChoicePicker = ({
  label,
  searchLabel,
  choices,
  onChoose,
}: ChoicePickerProps) => {
  const [open, setOpen] = useState(false)
  const [search, setSearch] = useState("")
  const filter = search.trim().toLowerCase()
  const idFilter = filter.replace(/^#/, "")
  const results = choices.filter(
    (choice) =>
      choice.name.toLowerCase().includes(filter) ||
      String(choice.id) === idFilter,
  )

  return (
    <Popover
      open={open}
      onOpenChange={(value) => {
        setOpen(value)

        if (!value) {
          setSearch("")
        }
      }}
    >
      <PopoverTrigger asChild>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={!choices.length}
          className="w-full justify-start text-xs has-[>svg]:px-2"
        >
          <Plus className="size-3.5" />
          {label}
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="start"
        collisionPadding={12}
        className="w-72 max-w-[calc(100vw-2rem)] p-2"
        aria-label={searchLabel}
      >
        <div className="relative">
          <Search className="pointer-events-none absolute top-2.5 left-2.5 size-4 text-muted-foreground" />
          <Input
            aria-label={searchLabel}
            placeholder={searchLabel}
            className="pl-8"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
        </div>
        <div
          className="mt-1 max-h-[min(14rem,calc(var(--radix-popover-content-available-height)-4rem))] overflow-auto overscroll-contain"
          role="group"
          aria-label="Search results"
        >
          {results.length === 0 && (
            <p
              role="status"
              className="px-2 py-3 text-xs text-muted-foreground"
            >
              No matches.
            </p>
          )}
          {results.map((choice) => (
            <Button
              key={choice.id}
              type="button"
              variant="ghost"
              className="h-auto w-full justify-start gap-2 p-2 text-left font-normal max-lg:min-h-11"
              onClick={() => {
                onChoose(choice.id)
                setOpen(false)
                setSearch("")
              }}
            >
              {choice.color && (
                <span
                  className="size-2 shrink-0 rounded-full"
                  style={{ backgroundColor: choice.color }}
                />
              )}
              <span className="min-w-0 flex-1 truncate">{choice.name}</span>
              {choice.detail && (
                <span className="max-w-[50%] shrink-0 truncate text-xs text-muted-foreground">
                  {choice.detail}
                </span>
              )}
            </Button>
          ))}
        </div>
      </PopoverContent>
    </Popover>
  )
}

export const InspectorActions = ({
  deleteName,
  creating,
  dirty,
  busy,
  error,
  warning,
  saveDisabled = false,
  onDelete,
  onDiscard,
}: {
  deleteName?: string
  creating: boolean
  dirty: boolean
  busy: boolean
  error: string | null
  warning?: string
  saveDisabled?: boolean
  onDelete?: () => void
  onDiscard: () => void
}) => (
  <div className="border-t bg-card max-lg:sticky max-lg:bottom-(--editor-actions-bottom) max-lg:z-10">
    {(error || (warning && !busy)) && (
      <div className="grid max-h-36 gap-2 overflow-y-auto px-3 pt-2 text-xs leading-relaxed">
        {warning && !busy && (
          <p role="status" className="text-amber-600 dark:text-amber-400">
            {warning}
          </p>
        )}
        {error && (
          <p
            role="alert"
            className="flex gap-2 rounded-md border border-destructive/30 bg-destructive/8 px-3 py-2"
          >
            <CircleAlert
              className="mt-0.5 size-4 shrink-0 text-destructive"
              aria-hidden="true"
            />
            <span className="wrap-anywhere">{error}</span>
          </p>
        )}
      </div>
    )}
    <div className="flex items-center justify-between gap-2 p-3">
      {onDelete && (
        <AlertDialog>
          <AlertDialogTrigger asChild>
            <Button
              type="button"
              size="icon-sm"
              variant="ghost"
              className="text-muted-foreground hover:text-destructive max-lg:size-10"
              disabled={busy}
              aria-label={`Delete ${deleteName}`}
              title={`Delete ${deleteName}`}
            >
              <Trash2 className="size-4" />
            </Button>
          </AlertDialogTrigger>
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>Delete {deleteName}?</AlertDialogTitle>
              <AlertDialogDescription>
                This permanently deletes {deleteName}. Any blockers will be
                shown in the inspector.
              </AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel>Cancel</AlertDialogCancel>
              <AlertDialogAction
                className={buttonVariants({ variant: "destructive" })}
                onClick={onDelete}
              >
                Delete
              </AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      )}
      <div className="ml-auto flex items-center gap-1">
        {dirty && (
          <Button
            type="button"
            size="sm"
            variant="ghost"
            onClick={onDiscard}
            disabled={busy}
          >
            Discard
          </Button>
        )}
        <Button
          type="submit"
          size="sm"
          disabled={busy || saveDisabled || (!dirty && !creating)}
        >
          {busy && <LoaderCircle className="size-4 animate-spin" />}
          {!busy && (creating ? <Plus /> : <Save />)}
          {creating ? (
            "Create"
          ) : (
            <span>
              Save<span className="max-[400px]:hidden"> changes</span>
            </span>
          )}
        </Button>
      </div>
    </div>
  </div>
)

export const SelectedChoices = ({
  choices,
  ids,
  onRemove,
}: {
  choices: Choice[]
  ids: number[]
  onRemove: (id: number) => void
}) =>
  ids.map((id) => {
    const choice = choices.find((candidate) => candidate.id === id)
    const name = choice?.name ?? `#${id}`

    return (
      <span
        key={id}
        className="inline-flex max-w-full items-center gap-1.5 rounded-md border bg-card pl-2 text-xs"
      >
        {choice?.color && (
          <span
            className="size-1.5 shrink-0 rounded-full"
            style={{ backgroundColor: choice.color }}
          />
        )}
        <span className="truncate" title={name}>
          {name}
        </span>
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          className="size-6 max-lg:size-10"
          aria-label={`Remove ${name}`}
          onClick={() => onRemove(id)}
        >
          <X className="size-3" />
        </Button>
      </span>
    )
  })
