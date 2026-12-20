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
import { LEADERBOARD } from "@/features/maps/utils/constants"
import { getReplayUrl } from "@/features/maps/utils/replay"
import { createReplayPress } from "@/features/maps/utils/replayPress"
import { cn } from "@/lib/utils"

interface Props {
  score: Score
  inline?: boolean
}

const ReplayButton = ({ score, inline }: Props) => {
  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const openReplay = useReplayStore((state) => state.openReplay)

  if (score.type !== LEADERBOARD.BeatLeader || !score.beatLeaderScoreId) {
    return null
  }

  const button = (
    <Button
      type="button"
      size="xs"
      variant={inline ? "ghost" : "outline"}
      aria-label="Watch replay"
      title={isDesktop && inline ? "Watch replay" : undefined}
      onClick={() => openReplay(score)}
      className={cn(
        "relative max-lg:touch-manipulation max-lg:select-none max-lg:[-webkit-touch-callout:none] max-lg:after:absolute max-lg:after:size-11",
        inline &&
          "size-8 p-0 hover:bg-transparent hover:text-inherit hover:opacity-70 has-[>svg]:px-0 md:size-6",
      )}
    >
      {inline ? (
        <SquarePlay className="size-4 md:size-5" />
      ) : (
        <Play className="size-3" />
      )}
    </Button>
  )

  if (isDesktop) {
    return button
  }

  return (
    <ReplayLinks key={score.beatLeaderScoreId} score={score}>
      {button}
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
  const [, copy] = useCopyToClipboard()
  const [press] = useState(() => createReplayPress(() => setOpen(true)))
  useUnmount(press.onPointerCancel)

  const copyLink = async (viewer: ReplayViewer) => {
    const url = getReplayUrl(score, viewer)

    if (url && (await copy(url))) {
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
        {REPLAY_VIEWERS.map((viewer) => (
          <Button
            key={viewer}
            type="button"
            variant="ghost"
            className="h-11 w-full justify-start gap-3"
            aria-label={`Copy ${viewer} replay link`}
            onClick={() => void copyLink(viewer)}
          >
            <ReplayViewerIcon viewer={viewer} className="size-5" />
            {viewer}
            <Copy aria-hidden className="ml-auto text-muted-foreground" />
          </Button>
        ))}
      </PopoverContent>
    </Popover>
  )
}

export default ReplayButton
