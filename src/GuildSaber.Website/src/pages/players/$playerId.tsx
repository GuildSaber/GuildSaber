import type { ReactNode } from "react"
import { useQuery } from "@tanstack/react-query"
import { createFileRoute, Navigate } from "@tanstack/react-router"
import { SearchX, Users } from "lucide-react"
import { isDefined, isString } from "remeda"
import type { GuildExtended, Player, PlayerExtended } from "@/client"
import ErrorState from "@/components/ErrorState"
import { Skeleton } from "@/components/ui/skeleton"
import { useGuildContext } from "@/features/guilds/hooks/useGuildRoute"
import { contextSearch } from "@/features/guilds/utils/navigation"
import { RankedScoreSkeleton } from "@/features/maps/components/RankedScoreList/RankedScoreSkeleton"
import PlayerAchievements from "@/features/players/components/PlayerAchievements"
import PlayerHeader from "@/features/players/components/PlayerHeader"
import PlayerRankingBar from "@/features/players/components/PlayerRankingBar"
import PlayerScores from "@/features/players/components/PlayerScores"
import { usePlayerProfile } from "@/features/players/hooks/usePlayerProfile"
import { playerProgressOptions } from "@/features/players/queries/ranking"
import {
  profileGuildId,
  profileRedirect,
} from "@/features/players/utils/profileNavigation"

const PlayerProfile = () => {
  const { playerId } = Route.useParams()
  const search = Route.useSearch()

  const { player, members, viewer, isLoading, isError } =
    usePlayerProfile(playerId)

  const guildId = profileGuildId(members, search.guild)
  const requestedContext =
    search.guild === String(guildId) && search.context
      ? Number(search.context)
      : undefined

  const scope = useGuildContext(guildId, requestedContext)

  const { guild, context, defaultId } = scope
  const activeId = context?.id

  const hasGuild = isDefined(guildId)
  const hasRanking = isDefined(guild) && isDefined(activeId)

  if (isLoading) {
    return <PlayerProfileSkeleton />
  }

  if (isError) {
    return <ErrorState title="Could not load player" />
  }

  if (!player) {
    return (
      <ErrorState
        icon={SearchX}
        title="Player not found"
        variant="warning"
        description="Check the profile link or return to the home page."
      />
    )
  }

  const redirect = profileRedirect(
    search,
    guildId,
    guild && { activeId, defaultId },
  )

  if (redirect) {
    return (
      <Navigate
        to="/players/$playerId"
        params={{ playerId }}
        search={(prev) => ({
          ...(redirect.resetFilters ? contextSearch(prev) : prev),
          guild: redirect.guild,
          context: undefined,
        })}
        replace
        resetScroll={false}
        hash
      />
    )
  }

  const navigation = hasGuild && (
    <PlayerRankingBar
      playerId={player.id}
      viewer={viewer}
      members={members}
      guildId={guildId}
      contexts={guild?.contexts}
      contextId={activeId}
      defaultId={defaultId}
    />
  )

  return (
    <main className="space-y-4 max-lg:pb-16">
      {hasRanking ? (
        <Ranking
          player={player}
          guild={guild}
          contextId={activeId}
          viewer={viewer}
          navigation={navigation}
        />
      ) : (
        <>
          <PlayerHeader player={player} loadingProgress={scope.isLoading} />
          {navigation}
          <RankingStatus {...scope} />
        </>
      )}
    </main>
  )
}

interface RankingProps {
  player: Player
  guild: GuildExtended
  contextId: number
  viewer: PlayerExtended | null
  navigation: ReactNode
}

const Ranking = ({
  player,
  guild,
  contextId,
  viewer,
  navigation,
}: RankingProps) => {
  const ranking = {
    guildId: guild.guild.id,
    contextId,
    playerId: player.id,
    viewer,
  }

  const {
    data: progress,
    isLoading,
    isError,
  } = useQuery(playerProgressOptions(ranking))

  const isSelf = viewer?.player.id === player.id

  return (
    <>
      <PlayerHeader
        player={player}
        contextId={contextId}
        categories={guild.categories}
        progress={progress}
        loadingProgress={isLoading}
      />
      {navigation}
      {isError && (
        <p role="alert" className="text-sm text-muted-foreground">
          Could not load achievements. Please try again in a moment.
        </p>
      )}
      {progress && (
        <PlayerAchievements
          key={`${contextId}-${player.id}-${isSelf}`}
          progress={progress}
          contextId={contextId}
          playerId={player.id}
          isSelf={isSelf}
        />
      )}
      <PlayerScores guild={guild} ranking={ranking} />
    </>
  )
}

const RankingStatus = ({
  guildId,
  guild,
  isLoading,
  refetch,
}: ReturnType<typeof useGuildContext>) => {
  if (!isDefined(guildId)) {
    return (
      <div className="flex flex-col items-center gap-2 border-t py-10 text-sm text-muted-foreground">
        <Users aria-hidden className="size-7" />
        This player hasn't joined any guilds yet.
      </div>
    )
  }

  if (isLoading) {
    return <PlayerRankingSkeleton />
  }

  if (!guild) {
    return (
      <ErrorState
        title="Could not load this guild"
        description="Try again or select another guild."
        actions={[{ label: "Try again", onClick: () => void refetch() }]}
      />
    )
  }

  return (
    <p role="status" className="py-6 text-sm text-muted-foreground">
      No ranking contexts yet.
    </p>
  )
}

const PlayerProfileSkeleton = () => (
  <div
    role="status"
    aria-label="Loading player profile"
    className="space-y-4 max-lg:pb-16"
  >
    <div className="flex flex-wrap items-center gap-4">
      <div className="grid min-w-0 flex-1 basis-80 grid-cols-[auto_minmax(0,1fr)] items-center gap-x-4 gap-y-3">
        <Skeleton className="size-16 rounded-xl sm:row-span-2 sm:size-24" />
        <Skeleton className="h-6 w-full max-w-40 sm:self-end" />
        <Skeleton className="h-7 w-full max-w-64 max-sm:col-span-full sm:self-start" />
      </div>
      <Skeleton className="h-20 w-full rounded-xl sm:w-72" />
    </div>

    <div className="flex h-11 items-center gap-2 border-b">
      <Skeleton className="size-7 shrink-0 rounded-lg" />
      <Skeleton className="hidden h-4 w-36 sm:block" />
      <Skeleton className="h-8 w-40" />
      <Skeleton className="ml-auto h-4 w-20" />
    </div>
    <PlayerRankingSkeleton />
  </div>
)

const PlayerRankingSkeleton = () => (
  <div>
    <div className="mb-3 leading-none font-semibold">Ranked scores</div>
    <RankedScoreSkeleton />
  </div>
)

export const Route = createFileRoute("/players/$playerId")({
  validateSearch: ({ guild, context }) => ({
    guild: isString(guild) ? guild : undefined,
    context: isString(context) ? context : undefined,
  }),
  component: PlayerProfile,
  pendingComponent: PlayerProfileSkeleton,
})
