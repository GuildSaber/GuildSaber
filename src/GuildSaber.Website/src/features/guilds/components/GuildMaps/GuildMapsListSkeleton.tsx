import { Skeleton } from "@/components/ui/skeleton"
import { GuildMapRowSkeleton } from "@/features/guilds/components/GuildMaps/GuildMapRow/GuildMapRowSkeleton"

export const GuildMapsListSkeleton = ({
  pageSize = 10,
}: {
  pageSize?: number
}) => (
  <div role="status" aria-label="Loading ranked maps">
    <div className="mb-3">
      <div className="leading-none font-semibold">Ranked Maps</div>
      <div className="flex h-5 items-center">
        <Skeleton className="h-3 w-18 rounded-sm" />
      </div>
    </div>

    <div className="grid grid-cols-1 gap-3 xl:grid-cols-2">
      {Array.from({ length: pageSize }, (_, i) => (
        <GuildMapRowSkeleton key={i} />
      ))}
    </div>
  </div>
)
