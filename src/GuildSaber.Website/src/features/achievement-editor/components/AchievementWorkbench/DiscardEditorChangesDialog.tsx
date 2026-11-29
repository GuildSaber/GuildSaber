import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog"
import { Button } from "@/components/ui/button"
import { useCallback, useEffect } from "react"
import { useBeforeUnload, useBlocker, type Blocker } from "react-router"

interface Props {
  busy: boolean
  dirty: boolean
  blocker: Blocker
  pending?: boolean
  onCancel?: () => void
  onDiscard?: () => void
}

export const useEditorNavigationGuard = (busy: boolean, dirty: boolean) => {
  const shouldBlock = dirty || busy
  const blocker = useBlocker(shouldBlock)
  useBeforeUnload(
    useCallback(
      (event: BeforeUnloadEvent) => {
        if (shouldBlock) {
          event.preventDefault()
        }
      },
      [shouldBlock],
    ),
  )

  useEffect(() => {
    if (blocker.state === "blocked" && !shouldBlock) {
      blocker.proceed()
    }
  }, [blocker, shouldBlock])

  return blocker
}

export const DiscardEditorChangesDialog = ({ busy, dirty, blocker, pending, onCancel, onDiscard }: Props) => {
  const shouldBlock = dirty || busy

  return (
    <AlertDialog
      open={Boolean(pending && dirty) || (shouldBlock && blocker.state === "blocked")}
      onOpenChange={(open) => {
        if (open) {
          return
        }

        onCancel?.()

        if (blocker.state === "blocked") {
          blocker.reset()
        }
      }}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{busy ? "Change in progress" : "Discard unsaved changes?"}</AlertDialogTitle>
          <AlertDialogDescription>
            {busy
              ? "Stay on the page until GuildSaber finishes saving your change."
              : "Your current edits will be lost."}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{busy ? "Stay here" : "Keep editing"}</AlertDialogCancel>
          {!busy && (
            <Button
              type="button"
              variant="destructive"
              onClick={() => {
                if (blocker.state === "blocked") {
                  blocker.proceed()
                } else {
                  onDiscard?.()
                }
              }}
            >
              Discard changes
            </Button>
          )}
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
