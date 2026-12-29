import { Crosshair, Plus, X } from "lucide-react"
import { useState } from "react"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import {
  Command,
  CommandEmpty,
  CommandInput,
  CommandItem,
  CommandList,
} from "@/components/ui/command"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"

export interface Choice {
  id: number
  name: string
  color?: string
  detail?: string
}

export const choicesById = <T extends Choice>(choices: readonly T[]) =>
  new Map(choices.map((choice) => [choice.id, choice]))

export type GraphPick = (
  | { kind: "prerequisite"; groupKey: string }
  | { kind: "checkpoint" }
) & {
  ids: number[]
  onChange: (ids: number[]) => void
}

interface ChoicePickerProps {
  label: string
  searchLabel: string
  choices: readonly Choice[]
  onChoose: (id: number) => void
}

export function AchievementPicker({
  onPickFromGraph,
  ...props
}: ChoicePickerProps & { onPickFromGraph: () => void }) {
  return (
    <div className="flex flex-wrap gap-2 max-[22rem]:gap-1">
      {props.choices.length > 0 && (
        <div className="min-w-fit flex-1">
          <ChoicePicker {...props} />
        </div>
      )}
      <Button
        type="button"
        size="sm"
        variant="secondary"
        className="text-xs has-[>svg]:px-2 max-[22rem]:has-[>svg]:px-1.5"
        aria-label="Pick from graph"
        title="Pick from graph"
        onClick={onPickFromGraph}
      >
        <Crosshair /> Graph
      </Button>
    </div>
  )
}

function matchChoice(id: string, search: string, keywords: string[] = []) {
  const filter = search.trim().toLowerCase()
  const matchesId = id === filter.replace(/^#/, "")
  const matchesName = keywords.some((word) =>
    word.toLowerCase().includes(filter),
  )

  return matchesId || matchesName ? 1 : 0
}

export function ChoicePicker({
  label,
  searchLabel,
  choices,
  onChoose,
}: ChoicePickerProps) {
  const [open, setOpen] = useState(false)

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <Button
          type="button"
          size="sm"
          variant="outline"
          disabled={!choices.length}
          className="w-full justify-start text-xs has-[>svg]:px-2"
        >
          <Plus className="size-3.5" />
          {label}
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="start"
        collisionPadding={12}
        className="w-72 max-w-[calc(100vw-2rem)] p-0"
        aria-label={searchLabel}
      >
        <Command filter={matchChoice} label={searchLabel} loop>
          <CommandInput
            placeholder={searchLabel}
            aria-label={searchLabel}
            className="max-lg:text-base"
          />
          <CommandList
            label="Search results"
            className="max-h-[min(14rem,calc(var(--radix-popover-content-available-height)-3rem))] overscroll-contain p-1"
          >
            <CommandEmpty>No matches.</CommandEmpty>
            {choices.map((choice) => (
              <CommandItem
                key={choice.id}
                value={String(choice.id)}
                keywords={[choice.name]}
                className="cursor-pointer max-lg:min-h-11"
                onSelect={() => {
                  setOpen(false)
                  onChoose(choice.id)
                }}
              >
                {choice.color && (
                  <span
                    className="size-2 shrink-0 rounded-full"
                    style={{ backgroundColor: choice.color }}
                  />
                )}
                <span className="min-w-0 flex-1 truncate">{choice.name}</span>
                {choice.detail && (
                  <span className="max-w-1/2 shrink-0 truncate text-xs text-muted-foreground">
                    {choice.detail}
                  </span>
                )}
              </CommandItem>
            ))}
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  )
}

export function SelectedChoices({
  choices,
  ids,
  onRemove,
}: {
  choices: Choice[]
  ids: number[]
  onRemove: (id: number) => void
}) {
  if (!ids.length) {
    return null
  }

  const byId = choicesById(choices)

  return (
    <div className="flex min-w-0 flex-wrap gap-1.5">
      {ids.map((id) => {
        const choice = byId.get(id)
        const name = choice?.name ?? `#${id}`

        return (
          <Badge
            key={id}
            variant="secondary"
            className="max-w-full gap-1.5 rounded-md py-0 pr-0 font-normal"
          >
            {choice?.color && (
              <span
                className="size-2 shrink-0 rounded-full"
                style={{ backgroundColor: choice.color }}
              />
            )}
            <span className="truncate" title={name}>
              {name}
            </span>
            <Button
              type="button"
              variant="ghost"
              size="icon-sm"
              className="size-7 text-muted-foreground hover:text-destructive focus-visible:ring-inset max-lg:size-10"
              aria-label={`Remove ${name}`}
              onClick={() => onRemove(id)}
            >
              <X className="size-3.5" />
            </Button>
          </Badge>
        )
      })}
    </div>
  )
}
