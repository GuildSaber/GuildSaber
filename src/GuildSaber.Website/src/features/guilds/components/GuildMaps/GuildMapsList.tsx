import Pagination from "@/components/Pagination"
import { Skeleton } from "@/components/ui/skeleton"
import GuildMapRow from "@/features/guilds/components/GuildMaps/GuildMapRow"
import { GuildMapRowSkeleton } from "@/features/guilds/components/GuildMaps/GuildMapRow/GuildMapRowSkeleton"
import { useGuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { useGuildMaps } from "@/features/guilds/hooks/useGuildMaps"
import { useResponsivePageSize } from "@/hooks/useResponsivePageSize"
import { useMediaQuery } from "usehooks-ts"

const GuildMapsList = () => {
  const [filters, setFilters] = useGuildMapFilters()
  const hasTwoColumns = useMediaQuery("(min-width: 80rem)")
  const hasCompactRows = useMediaQuery("(max-width: 47.999rem)")

  const { page, pageSize } = useResponsivePageSize({
    page: filters.page,
    setPage: (nextPage) => setFilters({ page: nextPage }),
    isCompact: hasCompactRows,
    columns: hasTwoColumns ? 2 : 1,
  })

  const { scores, totalCount, totalPages, isLoading, isFetching } = useGuildMaps({ ...filters, page, pageSize })

  if (isLoading) {
    return <LoadingSkeleton pageSize={pageSize} />
  }

  return (
    <div>
      <div className="mb-3">
        <div className="leading-none font-semibold">Ranked Maps</div>
        <div className="text-muted-foreground text-sm">{totalCount} maps</div>
      </div>

      <div className="grid grid-cols-1 gap-3 xl:grid-cols-2">
        {scores?.map((score) => (
          <GuildMapRow key={score.rankedMap.id} score={score} />
        ))}
      </div>

      <Pagination totalPages={totalPages} isLoading={isFetching} />
    </div>
  )
}

const LoadingSkeleton = ({ pageSize }: { pageSize: number }) => (
  <div>
    <div className="leading-none font-semibold">Ranked Maps</div>
    <div className="text-muted-foreground flex items-center gap-2 text-sm">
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
