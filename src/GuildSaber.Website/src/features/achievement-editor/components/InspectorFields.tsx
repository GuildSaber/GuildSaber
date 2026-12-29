import { useId, type ComponentProps, type ReactNode } from "react"
import { Field, FieldDescription, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"

interface FieldProps {
  label: string
  hint?: string
}

function InspectorField({
  label,
  hint,
  children,
}: FieldProps & {
  children: (props: { id: string; "aria-describedby"?: string }) => ReactNode
}) {
  const id = useId()

  const description = hint ? `${id}-hint` : undefined

  return (
    <Field className="min-w-0 gap-1.5">
      <FieldLabel htmlFor={id} className="text-xs">
        {label}
      </FieldLabel>
      {children({ id, "aria-describedby": description })}
      {hint && (
        <FieldDescription id={description} className="text-xs">
          {hint}
        </FieldDescription>
      )}
    </Field>
  )
}

type InputProps = FieldProps &
  Omit<ComponentProps<typeof Input>, "onChange"> & {
    onChange: (value: string) => void
  }

export function InspectorInput({
  label,
  hint,
  onChange,
  ...props
}: InputProps) {
  return (
    <InspectorField label={label} hint={hint}>
      {(field) => (
        <Input
          {...field}
          {...props}
          onChange={(event) => onChange(event.target.value)}
        />
      )}
    </InspectorField>
  )
}

interface SelectProps<T> extends FieldProps {
  value: T
  options: ReadonlyArray<readonly [T, string]>
  onChange: (value: T) => void
}

export function InspectorSelect<T extends string | number | null>({
  label,
  hint,
  value,
  options,
  onChange,
}: SelectProps<T>) {
  return (
    <InspectorField label={label} hint={hint}>
      {(field) => (
        <Select
          value={String(value)}
          onValueChange={(selected) => {
            const match = options.find(([key]) => String(key) === selected)

            if (match) {
              onChange(match[0])
            }
          }}
        >
          <SelectTrigger
            {...field}
            className="w-full min-w-0 cursor-pointer [&_[data-slot=select-value]]:truncate"
          >
            <SelectValue />
          </SelectTrigger>
          <SelectContent
            align="start"
            collisionPadding={8}
            className="w-(--radix-select-trigger-width)"
          >
            {options.map(([key, name]) => (
              <SelectItem
                value={String(key)}
                key={String(key)}
                className="cursor-pointer wrap-anywhere max-lg:min-h-10"
              >
                {name}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      )}
    </InspectorField>
  )
}
