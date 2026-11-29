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
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import { cn } from "@/lib/utils"
import { CircleAlert, LoaderCircle, Plus, Save, Search, Trash2, X } from "lucide-react"
import { useId, useState, type ComponentProps, type ReactNode } from "react"

interface InspectorFieldProps {
  label: string
  hint?: string
  children: (control: { id: string; "aria-describedby"?: string }) => ReactNode
}

export const InspectorField = ({ label, hint, children }: InspectorFieldProps) => {
  const id = useId()
  const hintId = hint ? `${id}-hint` : undefined

  return (
    <div className="flex min-w-0 flex-col gap-1.5">
      <Label htmlFor={id} className="text-xs">
        {label}
      </Label>
      {children({ id, "aria-describedby": hintId })}
      {hint && (
        <p id={hintId} className="text-muted-foreground text-xs leading-relaxed">
          {hint}
        </p>
      )}
    </div>
  )
}

export const InspectorSelect = ({ className, ...props }: ComponentProps<"select">) => (
  <select
    {...props}
    className={cn(
      "border-input bg-background focus-visible:ring-ring/50 h-9 w-full min-w-0 rounded-md border px-2.5 text-sm outline-none focus-visible:ring-[3px] disabled:opacity-60",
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

export type GraphPick = ({ kind: "prerequisite"; groupKey: string } | { kind: "checkpoint" }) & {
  ids: number[]
  onChange: (ids: number[]) => void
}

export const ChoicePicker = ({
  label,
  searchLabel,
  choices,
  onChoose,
}: {
  label: string
  searchLabel: string
  choices: readonly Choice[]
  onChoose: (id: number) => void
}) => {
  const [open, setOpen] = useState(false)
  const [search, setSearch] = useState("")
  const filter = search.trim().toLowerCase()
  const idFilter = filter.replace(/^#/, "")
  const results = choices.filter(
    (choice) => choice.name.toLowerCase().includes(filter) || String(choice.id) === idFilter,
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
        <Button type="button" size="sm" variant="outline" disabled={!choices.length} className="w-full justify-start">
          <Plus className="size-3.5" />
          {label}
        </Button>
      </PopoverTrigger>
      <PopoverContent align="start" className="w-65 max-w-[calc(100vw-2rem)] p-2" aria-label={searchLabel}>
        <div className="relative">
          <Search className="text-muted-foreground pointer-events-none absolute top-2.5 left-2.5 size-4" />
          <Input
            aria-label={searchLabel}
            placeholder={searchLabel}
            className="pl-8"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
        </div>
        <div className="mt-1 max-h-56 overflow-auto" role="group" aria-label="Search results">
          {results.length === 0 && (
            <p role="status" className="text-muted-foreground px-2 py-3 text-xs">
              No matches.
            </p>
          )}
          {results.map((choice) => (
            <Button
              key={choice.id}
              type="button"
              variant="ghost"
              className="h-auto w-full justify-start gap-2 p-2 text-left font-normal"
              onClick={() => {
                onChoose(choice.id)
                setOpen(false)
                setSearch("")
              }}
            >
              {choice.color && (
                <span className="size-2 shrink-0 rounded-full" style={{ backgroundColor: choice.color }} />
              )}
              <span className="min-w-0 flex-1 truncate">{choice.name}</span>
              {choice.detail && (
                <span className="text-muted-foreground max-w-[50%] shrink-0 truncate text-xs">{choice.detail}</span>
              )}
            </Button>
          ))}
        </div>
      </PopoverContent>
    </Popover>
  )
}

export const InspectorFeedback = ({ error }: { error: string | null }) =>
  error && (
    <p
      role="alert"
      className="border-destructive/30 bg-destructive/8 flex gap-2 rounded-md border px-3 py-2 text-xs leading-relaxed"
    >
      <CircleAlert className="text-destructive mt-0.5 size-4 shrink-0" aria-hidden="true" />
      <span>{error}</span>
    </p>
  )

export const InspectorActions = ({
  deleteName,
  creating,
  dirty,
  busy,
  saveDisabled = false,
  onDelete,
  onReset,
}: {
  deleteName?: string
  creating: boolean
  dirty: boolean
  busy: boolean
  saveDisabled?: boolean
  onDelete?: () => void
  onReset: () => void
}) => (
  <div className="bg-card flex items-center justify-between gap-2 border-t p-3 max-lg:sticky max-lg:bottom-(--keyboard-inset,0px) max-lg:z-10 max-lg:pr-16">
    {onDelete && (
      <AlertDialog>
        <AlertDialogTrigger asChild>
          <Button
            type="button"
            size="icon-sm"
            variant="ghost"
            className="text-destructive"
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
              This permanently deletes {deleteName}. Any blockers will be shown in the inspector.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction className={buttonVariants({ variant: "destructive" })} onClick={onDelete}>
              Delete
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    )}
    <div className="ml-auto flex items-center gap-1">
      {dirty && (
        <Button type="button" size="sm" variant="ghost" onClick={onReset} disabled={busy}>
          Reset
        </Button>
      )}
      <Button type="submit" size="sm" disabled={busy || saveDisabled || (!dirty && !creating)}>
        {busy ? <LoaderCircle className="size-4 animate-spin" /> : <Save className="size-4" />}
        {creating ? "Create" : "Save changes"}
      </Button>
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
      <span key={id} className="bg-card inline-flex max-w-full items-center gap-1.5 rounded-md border pl-2 text-xs">
        {choice?.color && <span className="size-1.5 shrink-0 rounded-full" style={{ backgroundColor: choice.color }} />}
        <span className="truncate" title={name}>
          {name}
        </span>
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          className="size-6"
          aria-label={`Remove ${name}`}
          onClick={() => onRemove(id)}
        >
          <X className="size-3" />
        </Button>
      </span>
    )
  })
