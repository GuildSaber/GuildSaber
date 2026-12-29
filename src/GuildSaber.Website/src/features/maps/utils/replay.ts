import type { Score } from "@/client"
import type { ReplayViewer } from "@/features/maps/stores/replayStore"

export const ScoreType = {
  BeatLeader: "BeatLeader",
  ScoreSaber: "ScoreSaber",
} as const satisfies { [Type in Score["type"]]: Type }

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

export const getReplayViewer = (score: Score, preferred: ReplayViewer | null) =>
  score.type === ScoreType.ScoreSaber ? "ChroViewer" : preferred

export const getReplayUrl = (score: Score, viewer: ReplayViewer) => {
  if (score.type === ScoreType.BeatLeader && score.beatLeaderScoreId) {
    return viewer === "ChroViewer"
      ? `https://chroviewer.com/?scoreIdBL=${score.beatLeaderScoreId}`
      : `https://replay.beatleader.com/?scoreId=${score.beatLeaderScoreId}`
  }

  if (
    score.type === ScoreType.ScoreSaber &&
    score.hasReplay &&
    viewer === "ChroViewer" &&
    score.scoreSaberScoreId
  ) {
    return `https://chroviewer.com/?scoreId=${score.scoreSaberScoreId}`
  }

  return null
}
