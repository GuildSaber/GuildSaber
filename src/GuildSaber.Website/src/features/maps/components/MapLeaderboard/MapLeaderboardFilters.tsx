import { Search } from "lucide-react"
import type { PointLite } from "@/client"
import { FilterSelect } from "@/components/SideBar/SidebarFilters"
import { Input } from "@/components/ui/input"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { useFilterSearch } from "@/features/maps/hooks/useListFilters"
import { useMapLeaderboardFilters } from "@/features/maps/hooks/useMapLeaderboardFilters"
import { LEADERBOARD_SORT_BY, ORDER_BY } from "@/features/maps/utils/constants"

interface Props {
  contextPoints: PointLite[]
  activePoint: PointLite
}

const MapLeaderboardFilters = ({ contextPoints, activePoint }: Props) => {
  const [filters, updateFilters] = useMapLeaderboardFilters()
  const [search, setSearchDraft] = useFilterSearch(
    filters.search,
    updateFilters,
  )

  return (
    <div className="flex w-full flex-wrap gap-2 sm:w-auto">
      <div className="relative w-full sm:w-50">
        <Search className="absolute top-1/2 left-2 size-3.5 -translate-y-1/2 text-muted-foreground" />
        <Input
          className="h-8 w-full pl-7"
          placeholder="Search player..."
          aria-label="Search player"
          value={search}
          onChange={(event) => setSearchDraft(event.target.value)}
        />
      </div>

      {contextPoints.length > 1 && (
        <Select
          value={String(activePoint.id)}
          onValueChange={(point) => updateFilters({ point })}
        >
          <SelectTrigger
            aria-label="Point"
            size="sm"
            className="flex-1 md:w-auto"
          >
            <SelectValue placeholder="Point" />
          </SelectTrigger>

          <SelectContent>
            {contextPoints.map((point) => (
              <SelectItem key={String(point.id)} value={String(point.id)}>
                {point.name}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      )}

      <FilterSelect
        inline
        label="Sort"
        value={filters.sortBy}
        options={LEADERBOARD_SORT_BY}
        onChange={(sortBy) => updateFilters({ sortBy })}
      />
      <FilterSelect
        inline
        label="Order"
        value={filters.order}
        options={ORDER_BY}
        onChange={(order) => updateFilters({ order })}
      />
    </div>
  )
}

export default MapLeaderboardFilters
