import { useState } from "react"
import type { Category } from "@/client"
import {
  FilterSelect,
  ResetFiltersButton,
} from "@/components/SideBar/SidebarFilters"
import {
  Field,
  FieldDescription,
  FieldGroup,
  FieldLabel,
  FieldSeparator,
} from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { Slider } from "@/components/ui/slider"
import { useSession } from "@/features/auth/hooks/useSession"
import { useGuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import MapCategoryFilter from "@/features/maps/components/MapCategoryFilter"
import { useFilterSearch } from "@/features/maps/hooks/useListFilters"
import {
  MAP_SCORE_STATUS,
  MAP_SORT_BY,
  MAX_BPM,
  MAX_STARS,
  MIN_BPM,
  MIN_STARS,
  ORDER_BY,
} from "@/features/maps/utils/constants"

interface RangeDescriptionProps {
  unit: string
  range: number[]
  className: string
}

const RangeDescription = ({
  unit,
  range,
  className,
}: RangeDescriptionProps) => {
  const min = <span className={className}>{range[0]}</span>
  const max = <span className={className}>{range[1]}</span>

  return (
    <FieldDescription>
      Only show maps with {unit} between {min} and {max}
    </FieldDescription>
  )
}

interface Props {
  categories?: Category[]
}

const GuildMapsFilters = ({ categories }: Props) => {
  const { data: session } = useSession()
  const [filters, updateFilters] = useGuildMapFilters()
  const [search, setSearchDraft] = useFilterSearch(
    filters.search,
    updateFilters,
  )

  const [starsDraft, setStarsDraft] = useState<number[]>()
  const [bpmDraft, setBpmDraft] = useState<number[]>()

  const stars = starsDraft ?? filters.stars
  const bpm = bpmDraft ?? filters.bpm

  const handleResetFilters = () => {
    setSearchDraft(undefined)
    setStarsDraft(undefined)
    setBpmDraft(undefined)
    void updateFilters(null)
  }

  return (
    <FieldGroup className="gap-4">
      <Field>
        <FieldLabel>Search</FieldLabel>
        <Input
          placeholder="Search..."
          value={search}
          onChange={(event) => setSearchDraft(event.target.value)}
        />
      </Field>

      <FieldSeparator />

      <FilterSelect
        label="Order"
        value={filters.order}
        options={ORDER_BY}
        onChange={(order) => updateFilters({ order })}
      />
      <FilterSelect
        label="Sort"
        value={filters.sort}
        options={MAP_SORT_BY}
        onChange={(sort) => updateFilters({ sort })}
      />
      {session && (
        <FilterSelect
          label="Score Status"
          value={filters.scoreStatus}
          options={MAP_SCORE_STATUS}
          onChange={(scoreStatus) => updateFilters({ scoreStatus })}
        />
      )}

      <FieldSeparator />

      <Field>
        <FieldLabel>Stars</FieldLabel>
        <RangeDescription
          unit="Stars"
          range={stars}
          className="font-semibold text-amber-400"
        />
        <Slider
          data-vaul-no-drag
          className="**:data-[slot=slider-range]:bg-amber-400 **:data-[slot=slider-thumb]:border-amber-400 **:data-[slot=slider-thumb]:ring-amber-400/50"
          value={stars}
          min={MIN_STARS}
          max={MAX_STARS}
          step={1}
          minStepsBetweenThumbs={0}
          onValueChange={setStarsDraft}
          onValueCommit={(value) => {
            setStarsDraft(undefined)
            updateFilters({ stars: value })
          }}
        />
      </Field>

      <Field>
        <FieldLabel>BPM</FieldLabel>
        <RangeDescription
          unit="BPM"
          range={bpm}
          className="font-semibold text-primary"
        />
        <Slider
          data-vaul-no-drag
          value={bpm}
          min={MIN_BPM}
          max={MAX_BPM}
          step={1}
          minStepsBetweenThumbs={0}
          onValueChange={setBpmDraft}
          onValueCommit={(value) => {
            setBpmDraft(undefined)
            updateFilters({ bpm: value })
          }}
        />
      </Field>

      <FieldSeparator />

      <MapCategoryFilter
        categories={categories}
        filters={filters}
        onChange={updateFilters}
      />

      <ResetFiltersButton onReset={handleResetFilters} />
    </FieldGroup>
  )
}

export default GuildMapsFilters
