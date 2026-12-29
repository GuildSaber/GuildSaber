import { useMediaQuery } from "usehooks-ts"
import type { ContextId, GuildExtended } from "@/client"
import Pagination from "@/components/Pagination"
import { Button } from "@/components/ui/button"
import GuildMapRow from "@/features/guilds/components/GuildMaps/GuildMapRow"
import { GuildMapsListSkeleton } from "@/features/guilds/components/GuildMaps/GuildMapsListSkeleton"
import { useGuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { useGuildMaps } from "@/features/guilds/hooks/useGuildMaps"
import { useResponsivePageSize } from "@/hooks/useResponsivePageSize"

interface Props {
  guild: GuildExtended
  contextId: ContextId
}

const GuildMapsList = ({ guild, contextId }: Props) => {
  const [filters, setFilters] = useGuildMapFilters()
  const hasTwoColumns = useMediaQuery("(min-width: 80rem)")
  const hasCompactRows = useMediaQuery("(max-width: 47.999rem)")

  const { page, pageSize } = useResponsivePageSize({
    page: filters.page,
    setPage: (nextPage) => void setFilters({ page: nextPage }),
    isCompact: hasCompactRows,
    columns: hasTwoColumns ? 2 : 1,
  })

  const {
    scores,
    totalCount,
    totalPages,
    isLoading,
    isFetching,
    isError,
    retry,
  } = useGuildMaps(guild, contextId, {
    ...filters,
    page,
    pageSize,
  })

  if (isLoading) {
    return <GuildMapsListSkeleton pageSize={pageSize} />
  }

  if (isError) {
    return (
      <div className="flex flex-wrap items-center gap-3">
        <p role="status">Could not load ranked maps and scores.</p>
        <Button variant="outline" onClick={retry} disabled={isFetching}>
          Try again
        </Button>
      </div>
    )
  }

  const gridStyle =
    hasTwoColumns && scores?.length
      ? { gridTemplateRows: `repeat(${Math.ceil(scores.length / 2)}, auto)` }
      : undefined

  return (
    <div>
      <div className="mb-3">
        <div className="leading-none font-semibold">Ranked Maps</div>
        <div className="text-sm text-muted-foreground">{totalCount} maps</div>
      </div>

      <div
        className="grid grid-cols-1 gap-3 xl:grid-flow-col xl:grid-cols-2"
        style={gridStyle}
      >
        {scores?.map((row) => (
          <GuildMapRow key={row.rankedMap.id} {...row} />
        ))}
      </div>

      <Pagination totalPages={totalPages} isLoading={isFetching} />
    </div>
  )
}

export default GuildMapsList
