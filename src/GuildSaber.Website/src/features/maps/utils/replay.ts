import type { Score } from "@/client"
import type { ReplayViewer } from "@/features/maps/stores/replayStore"

export const shouldOpenReplayInApp = (
  event: Pick<
    MouseEvent,
    | "button"
    | "altKey"
    | "ctrlKey"
    | "metaKey"
    | "shiftKey"
    | "defaultPrevented"
  >,
) =>
  event.button === 0 &&
  !event.defaultPrevented &&
  !event.altKey &&
  !event.ctrlKey &&
  !event.metaKey &&
  !event.shiftKey

export const getReplayUrl = (score: Score, viewer: ReplayViewer) => {
  if (score.type === "BeatLeader" && score.beatLeaderScoreId) {
    return viewer === "ChroViewer"
      ? `https://chroviewer.com/?scoreIdBL=${score.beatLeaderScoreId}`
      : `https://replay.beatleader.com/?scoreId=${score.beatLeaderScoreId}`
  }

  if (
    score.type === "ScoreSaber" &&
    viewer === "ChroViewer" &&
    score.scoreSaberScoreId
  ) {
    return `https://chroviewer.com/?scoreId=${score.scoreSaberScoreId}`
  }

  return null
}
