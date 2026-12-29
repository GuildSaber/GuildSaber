import { useBlocker } from "@tanstack/react-router"
import { useCallback, useEffect } from "react"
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

export type EditorNavigationBlocker = ReturnType<
  typeof useEditorNavigationGuard
>

interface Props {
  busy: boolean
  dirty: boolean
  blocker: EditorNavigationBlocker
  pending?: boolean
  onCancel?: () => void
  onDiscard?: () => void
}

export const useEditorNavigationGuard = (busy: boolean, dirty: boolean) => {
  const shouldBlock = dirty || busy

  const blocker = useBlocker({
    shouldBlockFn: useCallback(() => shouldBlock, [shouldBlock]),
    enableBeforeUnload: shouldBlock,
    withResolver: true,
  })

  useEffect(() => {
    if (blocker.status === "blocked" && !shouldBlock) {
      blocker.proceed()
    }
  }, [blocker, shouldBlock])

  return blocker
}

export const DiscardEditorChangesDialog = ({
  busy,
  dirty,
  blocker,
  pending,
  onCancel,
  onDiscard,
}: Props) => {
  const shouldBlock = dirty || busy

  return (
    <AlertDialog
      open={
        Boolean(pending && dirty) ||
        (shouldBlock && blocker.status === "blocked")
      }
      onOpenChange={(open) => {
        if (open) {
          return
        }

        onCancel?.()

        if (blocker.status === "blocked") {
          blocker.reset()
        }
      }}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>
            {busy ? "Change in progress" : "Discard unsaved changes?"}
          </AlertDialogTitle>
          <AlertDialogDescription>
            {busy
              ? "Stay on the page until GuildSaber finishes saving your change."
              : "Your current edits will be lost."}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>
            {busy ? "Stay here" : "Keep editing"}
          </AlertDialogCancel>
          {!busy && (
            <Button
              type="button"
              variant="destructive"
              onClick={() => {
                if (blocker.status === "blocked") {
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
