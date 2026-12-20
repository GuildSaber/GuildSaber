import { useEffect, useState } from "react"
import type { Category, EOrder, ERankedMapSorter } from "@/client"
import { Button } from "@/components/ui/button"
import { Checkbox } from "@/components/ui/checkbox"
import {
  Field,
  FieldDescription,
  FieldGroup,
  FieldLabel,
  FieldSeparator,
} from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { Slider } from "@/components/ui/slider"
import { useSession } from "@/features/auth/hooks/useSession"
import { useGuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import {
  MAP_SCORE_STATUS,
  MAP_SORT_BY,
  MAX_BPM,
  MAX_STARS,
  MIN_BPM,
  MIN_STARS,
  ORDER_BY,
} from "@/features/maps/utils/constants"
import { cn } from "@/lib/utils"

interface Props {
  categories?: Category[]
}

const GuildMapsFilters = ({ categories }: Props) => {
  const { data: session } = useSession()
  const [filters, setFilters] = useGuildMapFilters()

  const updateFilters = (newFilters: Partial<typeof filters>) => {
    setFilters({ ...newFilters, page: 1 })
  }

  // Only keep edits locally while typing or dragging. Navigation restores the URL values.
  const [searchDraft, setSearchDraft] = useState<string>()
  const [starsDraft, setStarsDraft] = useState<number[]>()
  const [bpmDraft, setBpmDraft] = useState<number[]>()
  const stars = starsDraft ?? filters.stars
  const bpm = bpmDraft ?? filters.bpm

  useEffect(() => {
    if (searchDraft === undefined) {
      return
    }

    const timer = window.setTimeout(() => {
      void setFilters({ search: searchDraft, page: 1 })
      setSearchDraft(undefined)
    }, 300)

    return () => window.clearTimeout(timer)
  }, [searchDraft, setFilters])

  const handleResetFilters = () => {
    setSearchDraft(undefined)
    setStarsDraft(undefined)
    setBpmDraft(undefined)
    setFilters(null)
  }

  const handleOrderChange = (v: EOrder) => {
    updateFilters({ order: v })
  }

  const handleSortChange = (v: ERankedMapSorter) => {
    updateFilters({ sort: v })
  }

  const handleScoreStatusChange = (v: keyof typeof MAP_SCORE_STATUS) => {
    updateFilters({ scoreStatus: v })
  }

  const handleCategoriesSelect = (categoryId: number | undefined) => () => {
    if (!categoryId) {
      return
    }

    const { categories: selectedCategories } = filters

    if (selectedCategories.includes(categoryId)) {
      updateFilters({
        categories: selectedCategories.filter((id) => id !== categoryId),
      })

      return
    }

    updateFilters({ categories: [...selectedCategories, categoryId] })
  }

  const handleMatchAnyCategoryChange = (v: boolean) => {
    updateFilters({ matchAnyCategory: v })
  }

  return (
    <FieldGroup className="gap-4">
      <Field>
        <FieldLabel>Search</FieldLabel>
        <Input
          placeholder="Search..."
          value={searchDraft ?? filters.search}
          onChange={(event) => setSearchDraft(event.target.value)}
        />
      </Field>

      <FieldSeparator />

      <Field>
        <FieldLabel>Order</FieldLabel>
        <Select value={filters.order} onValueChange={handleOrderChange}>
          <SelectTrigger id="checkout-exp-month-ts6">
            <SelectValue placeholder="Order by" />
          </SelectTrigger>
          <SelectContent>
            {Object.entries(ORDER_BY).map(([value, label]) => (
              <SelectItem key={value} value={value}>
                {label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </Field>

      <Field>
        <FieldLabel>Sort</FieldLabel>
        <Select value={filters.sort} onValueChange={handleSortChange}>
          <SelectTrigger id="checkout-exp-month-ts6">
            <SelectValue placeholder="Sort by" />
          </SelectTrigger>
          <SelectContent>
            {Object.entries(MAP_SORT_BY).map(([value, label]) => (
              <SelectItem key={value} value={value}>
                {label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </Field>

      {session && (
        <Field>
          <FieldLabel>Score Status</FieldLabel>
          <Select
            value={filters.scoreStatus}
            onValueChange={handleScoreStatusChange}
          >
            <SelectTrigger>
              <SelectValue placeholder="Score status" />
            </SelectTrigger>
            <SelectContent>
              {Object.entries(MAP_SCORE_STATUS).map(([value, { label }]) => (
                <SelectItem key={value} value={value}>
                  {label}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </Field>
      )}

      <FieldSeparator />

      <Field>
        <FieldLabel>Stars</FieldLabel>
        <FieldDescription>
          Only show maps with Stars between{" "}
          <span className="font-semibold text-amber-400">{stars[0]}</span> and{" "}
          <span className="font-semibold text-amber-400">{stars[1]}</span>
        </FieldDescription>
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
        <FieldDescription>
          Only show maps with BPM between{" "}
          <span className="font-semibold text-primary">{bpm[0]}</span> and{" "}
          <span className="font-semibold text-primary">{bpm[1]}</span>
        </FieldDescription>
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

      <Field>
        <FieldLabel className="flex items-center justify-between">
          Categories
        </FieldLabel>
        <div className="flex items-center gap-2">
          <Checkbox
            id="matchAnyCategory"
            checked={filters.matchAnyCategory}
            onCheckedChange={handleMatchAnyCategoryChange}
          />
          <Label htmlFor="matchAnyCategory" className="text-foreground">
            Match any
          </Label>
        </div>

        <div className="flex flex-wrap gap-2">
          {categories?.map((category) => {
            const categoryId = category.id

            if (!categoryId) {
              return null
            }

            const isSelected = filters.categories.includes(categoryId)

            return (
              <Button
                onClick={handleCategoriesSelect(category.id)}
                key={category.id}
                variant={isSelected ? "default" : "outline"}
                size="sm"
                className={cn("border", isSelected && "border-primary")}
              >
                {category.info?.name}
              </Button>
            )
          })}
        </div>
      </Field>

      <Button onClick={handleResetFilters} variant="destructive">
        Reset Filters
      </Button>
    </FieldGroup>
  )
}

export default GuildMapsFilters
