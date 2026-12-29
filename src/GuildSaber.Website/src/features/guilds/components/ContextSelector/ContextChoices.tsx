import { Check, Search } from "lucide-react"
import { useState } from "react"
import { isDefined } from "remeda"
import type { GuildContext } from "@/client"
import { Input } from "@/components/ui/input"
import ContextIcon from "@/features/guilds/components/ContextSelector/ContextIcon"
import { contextName } from "@/features/guilds/hooks/useGuildRoute"
import { cn } from "@/lib/utils"

interface Props {
  contexts: GuildContext[]
  selectedId: number
  searchable: boolean
  onSelect: (id: number) => void
}

const ContextChoices = ({
  contexts,
  selectedId,
  searchable,
  onSelect,
}: Props) => {
  const [search, setSearch] = useState("")

  const query = searchable ? search.trim().toLowerCase() : ""
  const results = contexts.filter((context) =>
    contextName(context).toLowerCase().includes(query),
  )

  return (
    <>
      {searchable && (
        <div className="relative mx-1 mb-1.5 shrink-0">
          <Search
            aria-hidden="true"
            className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground"
          />
          <Input
            type="search"
            aria-label="Search contexts"
            placeholder="Search contexts"
            className="pl-9 max-lg:min-h-11 max-lg:text-base"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
          />
        </div>
      )}
      <div className="min-h-0 space-y-1 overflow-y-auto overscroll-contain p-0.5">
        {results.map((context) => {
          const { id } = context

          if (!isDefined(id)) {
            return null
          }

          return (
            <ContextChoice
              key={id}
              context={context}
              selected={id === selectedId}
              onClick={() => onSelect(id)}
            />
          )
        })}
        {results.length === 0 && (
          <p role="status" className="p-3 text-sm text-muted-foreground">
            No matching contexts.
          </p>
        )}
      </div>
    </>
  )
}

interface ContextChoiceProps {
  context: GuildContext
  selected: boolean
  onClick: () => void
}

const ContextChoice = ({ context, selected, onClick }: ContextChoiceProps) => (
  <button
    type="button"
    aria-pressed={selected}
    onClick={onClick}
    className={cn(
      "flex min-h-12 w-full cursor-pointer items-start gap-2 rounded-lg px-3 py-2 text-left outline-hidden focus-visible:ring-2 focus-visible:ring-ring lg:min-h-0",
      selected ? "bg-[#FF8C35]/9" : "hover:bg-[#FF8C35]/5",
    )}
  >
    <ContextIcon
      context={context}
      className={cn(
        "mt-0.5 size-4 shrink-0",
        selected && "text-orange-700 dark:text-[#FFA666]",
      )}
    />

    <span className="min-w-0 flex-1">
      <span
        className={cn(
          "block text-[15px] font-medium wrap-anywhere lg:text-sm",
          selected && "text-orange-700 dark:text-[#FFA666]",
        )}
      >
        {contextName(context)}
      </span>

      {context.info?.description && (
        <span className="block text-xs wrap-anywhere text-muted-foreground">
          {context.info.description}
        </span>
      )}
    </span>

    <Check
      aria-hidden="true"
      className={cn(
        "mt-0.5 size-4 shrink-0 text-orange-700 dark:text-[#FFA666]",
        !selected && "invisible",
      )}
    />
  </button>
)

export default ContextChoices
