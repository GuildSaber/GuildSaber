import type { Category } from "@/client"
import {
  FilterSelect,
  ResetFiltersButton,
} from "@/components/SideBar/SidebarFilters"
import { FieldGroup, FieldSeparator } from "@/components/ui/field"
import MapCategoryFilter from "@/features/maps/components/MapCategoryFilter"
import { ORDER_BY } from "@/features/maps/utils/constants"
import { usePlayerScoreFilters } from "@/features/players/hooks/usePlayerScoreFilters"
import {
  PLAYER_SCORE_SORT_BY,
  PLAYER_SCORE_STATUS,
} from "@/features/players/utils/playerScores"

interface Props {
  categories: Category[]
}

const PlayerScoreFilters = ({ categories }: Props) => {
  const [filters, updateFilters] = usePlayerScoreFilters()

  return (
    <FieldGroup className="gap-4">
      <FilterSelect
        label="Order"
        value={filters.order}
        options={ORDER_BY}
        onChange={(order) => updateFilters({ order })}
      />
      <FilterSelect
        label="Sort"
        value={filters.sort}
        options={PLAYER_SCORE_SORT_BY}
        onChange={(sort) => updateFilters({ sort })}
      />
      <FilterSelect
        label="Score Status"
        value={filters.status}
        options={PLAYER_SCORE_STATUS}
        onChange={(status) => updateFilters({ status })}
      />
      {categories.length > 0 && (
        <>
          <FieldSeparator />
          <MapCategoryFilter
            categories={categories}
            filters={filters}
            onChange={updateFilters}
          />
        </>
      )}
      <ResetFiltersButton onReset={() => updateFilters(null)} />
    </FieldGroup>
  )
}

export default PlayerScoreFilters
