import { ArrowDown, ArrowUp, X } from "lucide-react"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"

interface Props {
  name: string
  index: number
  total: number
  onMove: (offset: -1 | 1) => void
  onRemove: () => void
}

export function OrderedItemActions({
  name,
  index,
  total,
  onMove,
  onRemove,
}: Props) {
  return (
    <>
      <ButtonGroup
        className="shrink-0 [&>button]:size-10 lg:[&>button]:size-7 @max-[15rem]:[&>button]:w-9"
        aria-label={`Reorder ${name}`}
      >
        <Button
          type="button"
          size="icon-sm"
          variant="ghost"
          aria-label={`Move ${name} up`}
          disabled={index === 0}
          onClick={() => onMove(-1)}
        >
          <ArrowUp className="size-3.5" />
        </Button>
        <Button
          type="button"
          size="icon-sm"
          variant="ghost"
          aria-label={`Move ${name} down`}
          disabled={index === total - 1}
          onClick={() => onMove(1)}
        >
          <ArrowDown className="size-3.5" />
        </Button>
      </ButtonGroup>
      <Button
        type="button"
        size="icon-sm"
        variant="ghost"
        className="size-10 text-muted-foreground hover:text-destructive lg:size-7 @max-[15rem]:w-9"
        aria-label={`Remove ${name}`}
        onClick={onRemove}
      >
        <X className="size-3.5" />
      </Button>
    </>
  )
}
