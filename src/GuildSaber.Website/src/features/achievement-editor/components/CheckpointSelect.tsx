import type { ComponentProps } from "react"
import { InspectorSelect } from "@/features/achievement-editor/components/InspectorControls"
import { cn } from "@/lib/utils"

interface Props extends ComponentProps<"select"> {
  checkpoints: ReadonlyArray<{ id: number; name: string }>
}

export function CheckpointSelect({
  checkpoints,
  children,
  className,
  ...props
}: Props) {
  return (
    <InspectorSelect
      className={cn(
        "h-8 w-auto cursor-pointer truncate px-1 text-xs max-sm:h-10",
        className,
      )}
      {...props}
    >
      {children}
      {checkpoints.map(({ id, name }, index) => (
        <option key={id} value={index}>
          {index + 1} · {name}
        </option>
      ))}
    </InspectorSelect>
  )
}
