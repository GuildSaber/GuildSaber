import { useMediaQuery } from "usehooks-ts"
import Pagination from "@/components/Pagination"
import { Button } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"
import GuildMapRow from "@/features/guilds/components/GuildMaps/GuildMapRow"
import { GuildMapRowSkeleton } from "@/features/guilds/components/GuildMaps/GuildMapRow/GuildMapRowSkeleton"
import { useGuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { useGuildMaps } from "@/features/guilds/hooks/useGuildMaps"
import { useResponsivePageSize } from "@/hooks/useResponsivePageSize"

const GuildMapsList = () => {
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
  } = useGuildMaps({
    ...filters,
    page,
    pageSize,
  })

  if (isLoading) {
    return <LoadingSkeleton pageSize={pageSize} />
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

const LoadingSkeleton = ({ pageSize }: { pageSize: number }) => (
  <div>
    <div className="leading-none font-semibold">Ranked Maps</div>
    <div className="flex items-center gap-2 text-sm text-muted-foreground">
      <Skeleton className="mt-1 h-3 w-18 rounded-sm" />
    </div>

    <div className="grid grid-cols-1 gap-3 xl:grid-cols-2">
      {Array.from({ length: pageSize }).map((_, i) => (
        <div key={i}>
          <GuildMapRowSkeleton />
        </div>
      ))}
    </div>
  </div>
)

export default GuildMapsList
