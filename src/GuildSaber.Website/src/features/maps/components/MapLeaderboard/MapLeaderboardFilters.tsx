import { Search } from "lucide-react"
import { type ChangeEvent } from "react"
import { useDebounceCallback } from "usehooks-ts"
import type { EOrder, ERankedMapLeaderboardSorter, PointLite } from "@/client"
import { Input } from "@/components/ui/input"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { useMapLeaderboardFilters } from "@/features/maps/hooks/useMapLeaderboardFilters"
import { LEADERBOARD_SORT_BY, ORDER_BY } from "@/features/maps/utils/constants"

interface Props {
  contextPoints: PointLite[]
  activePoint: PointLite
}

const MapLeaderboardFilters = ({ contextPoints, activePoint }: Props) => {
  const [filters, setFilters] = useMapLeaderboardFilters()

  const handlePointChange = (v: string) => setFilters({ point: v, page: 1 })
  const handleSortChange = (v: ERankedMapLeaderboardSorter) =>
    setFilters({ sortBy: v, page: 1 })
  const handleOrderChange = (v: EOrder) => setFilters({ order: v, page: 1 })
  const handleSearchChange = (e: ChangeEvent<HTMLInputElement>) =>
    setFilters({ search: e.target.value, page: 1 })
  const debouncedSearch = useDebounceCallback(handleSearchChange, 300)

  return (
    <div className="flex w-full flex-wrap gap-2 sm:w-auto">
      <div className="relative w-full sm:w-50">
        <Search className="absolute top-1/2 left-2 size-3.5 -translate-y-1/2 text-muted-foreground" />
        <Input
          className="h-8 w-full pl-7"
          placeholder="Search player..."
          defaultValue={filters.search}
          onChange={debouncedSearch}
        />
      </div>

      {contextPoints.length > 1 && (
        <Select
          value={String(activePoint.id)}
          onValueChange={handlePointChange}
        >
          <SelectTrigger size="sm" className="flex-1 md:w-auto">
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

      <Select value={filters.sortBy} onValueChange={handleSortChange}>
        <SelectTrigger size="sm" className="flex-1 md:w-auto">
          <SelectValue />
        </SelectTrigger>

        <SelectContent>
          {Object.entries(LEADERBOARD_SORT_BY).map(([value, label]) => (
            <SelectItem key={value} value={value}>
              {label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select value={filters.order} onValueChange={handleOrderChange}>
        <SelectTrigger size="sm" className="flex-1 md:w-auto">
          <SelectValue />
        </SelectTrigger>

        <SelectContent>
          {Object.entries(ORDER_BY).map(([value, label]) => (
            <SelectItem key={value} value={value}>
              {label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </div>
  )
}

export default MapLeaderboardFilters
