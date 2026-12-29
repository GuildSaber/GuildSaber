import type {
  EOrder,
  ERankedMapLeaderboardSorter,
  ERankedMapSorter,
} from "@/client"

export const ORDER_BY = {
  Asc: "Ascending",
  Desc: "Descending",
} satisfies Record<EOrder, string>

export const MAX_STARS = 100

export const MIN_STARS = 0

export const MAX_BPM = 800

export const MIN_BPM = 0

export const MAP_DIFFICULTY = {
  Easy: {
    color: "#3cb371",
    short: "E",
    long: "Easy",
  },
  Normal: {
    color: "#59b0f4",
    short: "N",
    long: "Normal",
  },
  Hard: {
    color: "#ee5e44",
    short: "H",
    long: "Hard",
  },
  Expert: {
    color: "#bf2a42",
    short: "Ex",
    long: "Expert",
  },
  ExpertPlus: {
    color: "#8f48db",
    short: "Ex+",
    long: "Expert+",
  },
}

export const MAP_SORT_BY = {
  Name: "Name",
  EditTime: "Edit Time",
  RankTime: "Rank Time",
  MapUploadTime: "Map Upload Time",
  RankedScoreTime: "Ranked Score Time",
  DifficultyStar: "Difficulty",
  AccuracyStar: "Accuracy",
  Id: "ID",
} satisfies Record<ERankedMapSorter, string>

export const MAP_SCORE_STATUS = {
  All: {
    label: "All",
    rankedScoreTypes: undefined,
    includeMapsWithoutScore: undefined,
  },
  Passed: {
    label: "Passed",
    rankedScoreTypes: "PointGiving",
    includeMapsWithoutScore: false,
  },
  Unpassed: {
    label: "Unpassed",
    rankedScoreTypes: "NonPointGivingNoPending",
    includeMapsWithoutScore: true,
  },
  Pending: {
    label: "Pending",
    rankedScoreTypes: "Pending",
    includeMapsWithoutScore: false,
  },
} as const

export const LEADERBOARD_SORT_BY = {
  Points: "Points",
  EffectiveScore: "Effective score",
} satisfies Record<ERankedMapLeaderboardSorter, string>
