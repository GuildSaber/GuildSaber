import { useId } from "react"
import { Button } from "@/components/ui/button"
import { Field, FieldLabel } from "@/components/ui/field"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"

type FilterOption = string | { label: string }

interface FilterProps<T extends string> {
  label: string
  value: T
  options: Record<T, FilterOption>
  onChange: (value: T) => void
  inline?: boolean
}

export const FilterSelect = <T extends string>({
  label,
  value,
  options,
  onChange,
  inline = false,
}: FilterProps<T>) => {
  const id = useId()

  const select = (
    <Select value={value} onValueChange={onChange}>
      <SelectTrigger
        id={id}
        aria-label={inline ? label : undefined}
        size={inline ? "sm" : "default"}
        className={inline ? "flex-1 md:w-auto" : "max-lg:min-h-11"}
      >
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        {Object.entries<FilterOption>(options).map(([key, option]) => (
          <SelectItem
            key={key}
            value={key}
            className={inline ? undefined : "max-lg:min-h-11"}
          >
            {typeof option === "string" ? option : option.label}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  )

  if (inline) {
    return select
  }

  return (
    <Field>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      {select}
    </Field>
  )
}

export const ResetFiltersButton = ({ onReset }: { onReset: () => void }) => (
  <Button
    type="button"
    variant="destructive"
    onClick={onReset}
    className="max-lg:h-11"
  >
    Reset Filters
  </Button>
)
