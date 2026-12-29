import { useRef } from "react"
import { useEventListener } from "usehooks-ts"
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import ReplayViewerIcon from "@/features/maps/components/ReplayViewerIcon"
import ReplayViewerPicker from "@/features/maps/components/ReplayViewerPicker"
import {
  REPLAY_VIEWERS,
  useReplayStore,
  type ReplayViewer,
} from "@/features/maps/stores/replayStore"
import {
  getReplayUrl,
  getReplayViewer,
  ScoreType,
} from "@/features/maps/utils/replay"

const DialogReplay = () => {
  const {
    open,
    score,
    viewer: preferred,
    setViewer,
    closeReplay,
  } = useReplayStore()

  const viewer = score ? getReplayViewer(score, preferred) : preferred

  const ref = useRef<HTMLDivElement>(null)

  useEventListener(
    "pointerdown",
    (event) => {
      const isOutside =
        ref.current && !ref.current.contains(event.target as Node)
      const isSelectOpen = document.querySelector("[data-slot=select-content]")

      if (isOutside && !isSelectOpen) {
        closeReplay()
      }
    },
    undefined,
    { capture: true },
  )

  if (!viewer) {
    return (
      <AlertDialog open={open} onOpenChange={closeReplay}>
        <AlertDialogContent
          ref={ref}
          aria-describedby={undefined}
          className="overflow-hidden p-0 sm:max-w-2xl"
        >
          <ReplayViewerPicker />
        </AlertDialogContent>
      </AlertDialog>
    )
  }

  const replayUrl = score ? getReplayUrl(score, viewer) : null

  return (
    <AlertDialog open={open} onOpenChange={closeReplay}>
      <AlertDialogContent
        ref={ref}
        aria-describedby={undefined}
        className="aspect-video min-w-2/3 p-0"
      >
        <AlertDialogTitle className="sr-only">{viewer} replay</AlertDialogTitle>
        {replayUrl ? (
          <iframe
            title={`${viewer} replay`}
            allow="fullscreen"
            width="100%"
            height="100%"
            src={replayUrl}
            className="rounded-lg"
          />
        ) : (
          <p className="flex h-full items-center justify-center text-sm text-muted-foreground">
            No replay available for this score.
          </p>
        )}

        {score?.type === ScoreType.BeatLeader && (
          <Select
            value={viewer}
            onValueChange={(value) => setViewer(value as ReplayViewer)}
          >
            <SelectTrigger
              aria-label="Replay viewer"
              size="sm"
              className="absolute top-full left-0 mt-2 bg-background!"
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {REPLAY_VIEWERS.map((option) => (
                <SelectItem key={option} value={option}>
                  <ReplayViewerIcon viewer={option} />
                  {option}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        )}
      </AlertDialogContent>
    </AlertDialog>
  )
}

export default DialogReplay
