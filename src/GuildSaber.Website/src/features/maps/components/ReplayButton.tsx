import { Copy, Play, SquarePlay } from "lucide-react"
import { useState, type ReactElement } from "react"
import { toast } from "sonner"
import { useCopyToClipboard, useMediaQuery, useUnmount } from "usehooks-ts"
import type { Score } from "@/client"
import { Button } from "@/components/ui/button"
import { Popover, PopoverAnchor, PopoverContent } from "@/components/ui/popover"
import ReplayViewerIcon from "@/features/maps/components/ReplayViewerIcon"
import {
  REPLAY_VIEWERS,
  useReplayStore,
  type ReplayViewer,
} from "@/features/maps/stores/replayStore"
import {
  getReplayUrl,
  getReplayViewer,
  shouldOpenReplayInApp,
} from "@/features/maps/utils/replay"
import { createReplayPress } from "@/features/maps/utils/replayPress"
import { cn } from "@/lib/utils"

interface Props {
  score: Score
  inline?: boolean
}

const ReplayButton = ({ score, inline }: Props) => {
  const isDesktop = useMediaQuery("(min-width: 64rem), (pointer: fine)")
  const openReplay = useReplayStore((state) => state.openReplay)
  const viewer = useReplayStore((state) => getReplayViewer(score, state.viewer))

  const url = getReplayUrl(score, viewer ?? "BeatLeader")

  if (!url) {
    return null
  }

  const content = inline ? (
    <SquarePlay className="size-4 md:size-5" />
  ) : (
    <Play className="size-3.5 md:size-3" />
  )
  const buttonProps = {
    size: "xs",
    variant: inline ? "ghost" : "outline",
    "aria-label": "Watch replay",
    className: cn(
      inline &&
        "size-8 p-0 hover:bg-transparent hover:text-inherit hover:opacity-70 has-[>svg]:px-0 md:size-6",
      !isDesktop &&
        "relative touch-manipulation select-none [-webkit-touch-callout:none]",
      !isDesktop && inline && "after:absolute after:size-11",
    ),
  } as const

  if (isDesktop) {
    return (
      <Button {...buttonProps} asChild>
        <a
          href={url}
          title="Watch replay"
          onClick={(event) => {
            if (shouldOpenReplayInApp(event)) {
              event.preventDefault()
              openReplay(score)
            }
          }}
        >
          {content}
        </a>
      </Button>
    )
  }

  return (
    <ReplayLinks key={score.id} score={score}>
      <Button {...buttonProps} type="button" onClick={() => openReplay(score)}>
        {content}
      </Button>
    </ReplayLinks>
  )
}

const ReplayLinks = ({
  score,
  children,
}: {
  score: Score
  children: ReactElement
}) => {
  const [open, setOpen] = useState(false)
  const [press] = useState(() => createReplayPress(() => setOpen(true)))

  const [, copy] = useCopyToClipboard()

  useUnmount(press.onPointerCancel)

  const copyLink = async (viewer: ReplayViewer, url: string) => {
    if (await copy(url)) {
      setOpen(false)
      toast.success(`${viewer} replay link copied`)
    } else {
      toast.error("Could not copy the replay link. Try again.")
    }
  }

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverAnchor
        asChild
        aria-description="Touch and hold to copy a replay link."
        {...press}
      >
        {children}
      </PopoverAnchor>
      <PopoverContent
        aria-label="Copy replay link"
        side="top"
        sideOffset={10}
        collisionPadding={12}
        className="w-56 rounded-xl p-1.5"
      >
        <p className="px-3 pt-1.5 pb-1 text-xs font-medium text-muted-foreground">
          Copy replay link
        </p>
        {REPLAY_VIEWERS.map((viewer) => {
          const url = getReplayUrl(score, viewer)

          if (!url) {
            return null
          }

          return (
            <Button
              key={viewer}
              type="button"
              variant="ghost"
              className="h-11 w-full justify-start gap-3"
              aria-label={`Copy ${viewer} replay link`}
              onClick={() => void copyLink(viewer, url)}
            >
              <ReplayViewerIcon viewer={viewer} className="size-5" />
              {viewer}
              <Copy aria-hidden className="ml-auto text-muted-foreground" />
            </Button>
          )
        })}
      </PopoverContent>
    </Popover>
  )
}

export default ReplayButton
