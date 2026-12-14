import { getRankedMapsWithScoresAtMe } from "@/client"
import { getRankedMapsOptions, getRankedMapsWithScoresAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import Pagination from "@/components/Pagination"
import { Skeleton } from "@/components/ui/skeleton"
import { useSession } from "@/features/auth/hooks/useSession"
import GuildMapRow from "@/features/guilds/components/GuildMaps/GuildMapRow"
import { GuildMapRowSkeleton } from "@/features/guilds/components/GuildMaps/GuildMapRow/GuildMapRowSkeleton"
import { useGuildMapFilters } from "@/features/guilds/hooks/useGuildMapFilters"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useResponsivePageSize } from "@/hooks/useResponsivePageSize"
import { MAP_SCORE_STATUS } from "@/utils/constants"
import { useQuery } from "@tanstack/react-query"
import { useMediaQuery } from "usehooks-ts"

const GuildMapsList = () => {
  const { data: session } = useSession()
  const { guildId, context } = useGuildRoute()
  const [filters, setFilters] = useGuildMapFilters()
  const hasTwoColumns = useMediaQuery("(min-width: 80rem)")
  const hasCompactRows = useMediaQuery("(max-width: 47.999rem)")
  const { page, pageSize } = useResponsivePageSize({
    page: filters.page,
    setPage: (nextPage) => setFilters({ page: nextPage }),
    isCompact: hasCompactRows,
    columns: hasTwoColumns ? 2 : 1,
  })

  const rankedMapsParams = {
    path: {
      contextId: context?.id ?? 0,
    },
    query: {
      search: filters.search,
      order: filters.order,
      sortBy: filters.sort,
      difficultyStarFrom: filters.stars[0],
      difficultyStarTo: filters.stars[1],
      bpmFrom: filters.bpm[0],
      bpmTo: filters.bpm[1],
      page,
      pageSize,
      categoryIds: filters.categories,
      matchAnyCategory: filters.matchAnyCategory,
    },
  }

  const rankedMapsQuery = useQuery({
    ...getRankedMapsOptions(rankedMapsParams),
    enabled: Boolean(context) && !session,
    placeholderData: (maps, previous) =>
      previous?.queryKey[0].path?.contextId === rankedMapsParams.path.contextId ? maps : undefined,
  })

  const { rankedScoreTypes, includeMapsWithoutScore } = MAP_SCORE_STATUS[filters.scoreStatus]

  const scoreParams = {
    ...rankedMapsParams,
    query: { ...rankedMapsParams.query, rankedScoreTypes, includeMapsWithoutScore },
  }
  const playerId = session?.player.id
  const membership = session?.members.find((member) => member.guildId === guildId)
  const rankedMapsWithScoresQuery = useQuery({
    queryKey: [...getRankedMapsWithScoresAtMeQueryKey(scoreParams), playerId, membership?.editedAt] as const,
    queryFn: async ({ signal }) =>
      (await getRankedMapsWithScoresAtMe({ ...scoreParams, signal, throwOnError: true })).data,
    // Keep the previous page while filtering, but never after switching accounts, contexts or membership.
    placeholderData: (scores, previous) => {
      if (!previous) {
        return
      }

      const [request, viewer, editedAt] = previous.queryKey

      if (
        request.path?.contextId === scoreParams.path.contextId &&
        viewer === playerId &&
        editedAt === membership?.editedAt
      ) {
        return scores
      }
    },
    enabled: Boolean(context) && Boolean(session),
  })

  const activeQuery = session ? rankedMapsWithScoresQuery : rankedMapsQuery

  const scores = session
    ? rankedMapsWithScoresQuery.data?.data
    : rankedMapsQuery.data?.data?.map((rankedMap) => ({ rankedMap, rankedScores: [] }))

  if (activeQuery.isLoading || !context) {
    return <LoadingSkeleton pageSize={pageSize} />
  }

  return (
    <div>
      <div className="mb-3">
        <div className="leading-none font-semibold">Ranked Maps</div>
        <div className="text-muted-foreground text-sm">{activeQuery.data?.totalCount} maps</div>
      </div>
      <div className="grid grid-cols-1 gap-3 xl:grid-cols-2">
        {scores?.map((score) => (
          <GuildMapRow key={score.rankedMap.id} score={score} />
        ))}
      </div>

      <Pagination totalPages={activeQuery.data?.totalPages as number} isLoading={activeQuery.isFetching} />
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
