import { parseAsString } from "nuqs"
import { useListFilters } from "@/features/maps/hooks/useListFilters"
import { LEADERBOARD_SORT_BY } from "@/features/maps/utils/constants"
import {
  listFilterParsers,
  parseFilterOption,
} from "@/features/maps/utils/mapFilters"

const parsers = {
  ...listFilterParsers("Desc"),
  point: parseAsString.withDefault(""),
  sortBy: parseFilterOption(LEADERBOARD_SORT_BY).withDefault("Points"),
  search: parseAsString.withDefault(""),
}

export const useMapLeaderboardFilters = () => useListFilters(parsers)

export type LeaderboardFilters = ReturnType<typeof useMapLeaderboardFilters>[0]
