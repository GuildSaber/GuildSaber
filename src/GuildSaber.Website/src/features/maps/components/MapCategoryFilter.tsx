import { useId } from "react"
import type { Category } from "@/client"
import { Button } from "@/components/ui/button"
import { Checkbox } from "@/components/ui/checkbox"
import { Field, FieldTitle } from "@/components/ui/field"
import { Label } from "@/components/ui/label"
import { cn } from "@/lib/utils"
import { displayName } from "@/utils/displayName"

interface CategoryFilters {
  categories: number[]
  matchAnyCategory: boolean
}

interface Props {
  categories?: Category[]
  filters: CategoryFilters
  onChange: (changes: Partial<CategoryFilters>) => void
}

const MapCategoryFilter = ({ categories, filters, onChange }: Props) => {
  const titleId = useId()
  const checkboxId = useId()

  const selected = filters.categories

  const toggle = (id: number) => {
    onChange({
      categories: selected.includes(id)
        ? selected.filter((categoryId) => categoryId !== id)
        : [...selected, id],
    })
  }

  return (
    <Field aria-labelledby={titleId}>
      <FieldTitle id={titleId}>Categories</FieldTitle>
      <div className="flex items-center gap-2">
        <Checkbox
          id={checkboxId}
          checked={filters.matchAnyCategory}
          onCheckedChange={(checked) =>
            onChange({ matchAnyCategory: checked === true })
          }
        />
        <Label htmlFor={checkboxId} className="text-foreground max-lg:min-h-11">
          Match any
        </Label>
      </div>

      <div className="flex flex-wrap gap-2">
        {categories?.map(({ id, info }) => {
          if (!id) {
            return null
          }

          const active = selected.includes(id)

          return (
            <Button
              key={id}
              type="button"
              aria-pressed={active}
              onClick={() => toggle(id)}
              variant={active ? "default" : "outline"}
              size="sm"
              className={cn(
                "border max-lg:min-h-11",
                active && "border-primary",
              )}
            >
              {displayName(info?.name, `Category #${id}`)}
            </Button>
          )
        })}
      </div>
    </Field>
  )
}

export default MapCategoryFilter
