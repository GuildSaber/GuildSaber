import type { ReactNode, SubmitEvent } from "react"
import { CircleAlert, LoaderCircle, Plus, Save, Trash2, X } from "lucide-react"
import { isDefined } from "remeda"
import { Alert, AlertDescription } from "@/components/ui/alert"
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
import { Badge } from "@/components/ui/badge"
import { Button, buttonVariants } from "@/components/ui/button"

interface Props {
  title: string
  icon: ReactNode
  id?: number
  headerAction?: ReactNode
  children: ReactNode
  dirty: boolean
  busy: boolean
  creating?: boolean
  saveDisabled?: boolean
  error: string | null
  warning?: string
  deleteName?: string
  onClose: () => void
  onDelete?: () => void
  onDiscard: () => void
  onSave: () => void
}

export function InspectorForm({
  title,
  icon,
  id,
  headerAction,
  children,
  dirty,
  busy,
  creating = false,
  saveDisabled = false,
  error,
  warning,
  deleteName,
  onClose,
  onDelete,
  onDiscard,
  onSave,
}: Props) {
  const canSave = !busy && !saveDisabled && (dirty || creating)
  const showWarning = Boolean(warning) && !busy

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    if (canSave) {
      onSave()
    }
  }

  return (
    <form
      onSubmit={submit}
      noValidate
      className="flex min-h-0 flex-1 flex-col max-lg:[&_:is(input,select)]:text-base max-lg:[&_button:not([role=checkbox])]:min-h-10 max-lg:[&_fieldset_:is(button,input,select,[tabindex])]:scroll-mb-[calc(4.25rem+var(--editor-actions-bottom))]"
    >
      <header className="flex shrink-0 items-center gap-2 border-b py-2 pr-2 pl-4">
        <span className="shrink-0 text-primary" aria-hidden>
          {icon}
        </span>
        <h2
          className="min-w-0 flex-1 truncate text-sm font-semibold"
          title={title}
        >
          {title}
        </h2>
        {isDefined(id) && (
          <Badge
            variant="secondary"
            className="text-muted-foreground tabular-nums"
          >
            #{id}
          </Badge>
        )}
        {dirty && (
          <span
            className="size-2 shrink-0 rounded-full bg-warning"
            title="Unsaved changes"
          >
            <span className="sr-only">Unsaved changes</span>
          </span>
        )}
        {headerAction}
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
      {children}
      <footer className="shrink-0 border-t bg-card max-lg:sticky max-lg:bottom-(--editor-actions-bottom) max-lg:z-10">
        {(Boolean(error) || showWarning) && (
          <div className="grid max-h-36 gap-2 overflow-y-auto px-3 pt-3">
            {showWarning && (
              <p role="status" className="text-xs leading-relaxed text-warning">
                {warning}
              </p>
            )}
            {error && (
              <Alert
                variant="destructive"
                className="border-destructive/30 bg-destructive/5 px-3 py-2"
              >
                <CircleAlert aria-hidden />
                <AlertDescription className="text-xs wrap-anywhere">
                  {error}
                </AlertDescription>
              </Alert>
            )}
          </div>
        )}
        <div className="flex items-center gap-2 p-3">
          {onDelete && deleteName && (
            <DeleteAction name={deleteName} busy={busy} onDelete={onDelete} />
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
            <Button type="submit" size="sm" disabled={!canSave}>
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
      </footer>
    </form>
  )
}

function DeleteAction({
  name,
  busy,
  onDelete,
}: {
  name: string
  busy: boolean
  onDelete: () => void
}) {
  return (
    <AlertDialog>
      <AlertDialogTrigger asChild>
        <Button
          type="button"
          size="icon-sm"
          variant="ghost"
          className="text-destructive hover:bg-destructive/10 hover:text-destructive max-lg:size-10"
          disabled={busy}
          aria-label={`Delete ${name}`}
          title={`Delete ${name}`}
        >
          <Trash2 className="size-4" />
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>Delete {name}?</AlertDialogTitle>
          <AlertDialogDescription>
            This will permanently delete this {name}. If it’s still in use,
            you’ll see which references to remove first.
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
  )
}
