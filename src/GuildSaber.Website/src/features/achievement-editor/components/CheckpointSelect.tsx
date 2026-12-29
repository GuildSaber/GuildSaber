import { useRef } from "react"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { cn } from "@/lib/utils"

interface Props {
  label: string
  checkpoints: ReadonlyArray<{ id: number; name: string }>
  summary: string
  current?: number
  includeStart?: boolean
  className?: string
  onJump: (index: number) => void
}

export function CheckpointSelect({
  label,
  checkpoints,
  summary,
  current,
  includeStart,
  className,
  onJump,
}: Props) {
  const destination = useRef<number | null>(null)

  return (
    <Select
      value={current?.toString() ?? ""}
      onValueChange={(value) => {
        destination.current = Number(value)
      }}
    >
      <SelectTrigger
        size="sm"
        aria-label={label}
        className={cn(
          "min-w-0 cursor-pointer gap-1 px-2 text-xs tabular-nums max-lg:min-h-10 [&_[data-slot=select-value]]:truncate",
          className,
        )}
      >
        <SelectValue placeholder={summary} />
      </SelectTrigger>
      <SelectContent
        align="end"
        collisionPadding={8}
        className="w-60 max-w-[calc(100vw-1rem)]"
        onCloseAutoFocus={(event) => {
          const index = destination.current
          destination.current = null

          if (index === null) {
            return
          }

          // The line list moves focus to the requested checkpoint after the popup closes.
          if (!includeStart) {
            event.preventDefault()
          }

          onJump(index)
        }}
      >
        {includeStart && (
          <SelectItem value="-1" className="max-lg:min-h-10">
            Line start
          </SelectItem>
        )}
        {checkpoints.map(({ id, name }, index) => (
          <SelectItem
            key={id}
            value={String(index)}
            textValue={name}
            className="cursor-pointer max-lg:min-h-10"
          >
            <span className="wrap-anywhere">
              {index + 1}. {name}
            </span>
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  )
}
