import { parseAsArrayOf, parseAsInteger, parseAsString } from "nuqs"
import { useListFilters } from "@/features/maps/hooks/useListFilters"
import {
  MAP_SCORE_STATUS,
  MAP_SORT_BY,
  MAX_BPM,
  MAX_STARS,
  MIN_BPM,
  MIN_STARS,
} from "@/features/maps/utils/constants"
import {
  mapFilterParsers,
  parseFilterOption,
} from "@/features/maps/utils/mapFilters"

const parsers = {
  ...mapFilterParsers("Asc"),
  search: parseAsString.withDefault(""),
  sort: parseFilterOption(MAP_SORT_BY).withDefault("DifficultyStar"),
  stars: parseAsArrayOf(parseAsInteger, ",").withDefault([
    MIN_STARS,
    MAX_STARS,
  ]),
  bpm: parseAsArrayOf(parseAsInteger, ",").withDefault([MIN_BPM, MAX_BPM]),
  scoreStatus: parseFilterOption(MAP_SCORE_STATUS).withDefault("All"),
}

export const useGuildMapFilters = () => useListFilters(parsers)

export type GuildMapFilters = ReturnType<typeof useGuildMapFilters>[0]
