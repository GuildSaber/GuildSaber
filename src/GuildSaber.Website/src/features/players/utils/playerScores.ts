import type { ERankedScoreSorter } from "@/client"

export const PLAYER_SCORE_SORT_BY = {
  Points: "Points",
  ScoreTime: "Date",
  Accuracy: "Accuracy",
  Score: "Score",
  DifficultyStar: "Difficulty",
  AccuracyStar: "Accuracy stars",
  EditTime: "Last updated",
} satisfies Record<ERankedScoreSorter, string>

export const PLAYER_SCORE_STATUS = {
  PointGiving: "Passes",
  All: "All scores",
  Pending: "Pending",
  NonPointGiving: "Not counted",
}
