import { useListFilters } from "@/features/maps/hooks/useListFilters"
import {
  mapFilterParsers,
  parseFilterOption,
} from "@/features/maps/utils/mapFilters"
import {
  PLAYER_SCORE_SORT_BY,
  PLAYER_SCORE_STATUS,
} from "@/features/players/utils/playerScores"

const parsers = {
  ...mapFilterParsers("Desc"),
  sort: parseFilterOption(PLAYER_SCORE_SORT_BY).withDefault("Points"),
  status: parseFilterOption(PLAYER_SCORE_STATUS).withDefault("PointGiving"),
}

export const usePlayerScoreFilters = () => useListFilters(parsers)

export type PlayerScoreFilters = ReturnType<typeof usePlayerScoreFilters>[0]
