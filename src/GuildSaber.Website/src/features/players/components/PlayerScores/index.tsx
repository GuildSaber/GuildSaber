import { useQuery } from "@tanstack/react-query"
import { Filter, Logs } from "lucide-react"
import { isDefined } from "remeda"
import type { GuildExtended } from "@/client"
import { SidebarPortal } from "@/components/SideBar"
import RankedScoreList from "@/features/maps/components/RankedScoreList"
import { RankedScoreRow } from "@/features/maps/components/RankedScoreList/RankedScoreRow"
import { scorePoint } from "@/features/maps/utils/leaderboardPoints"
import PlayerScoreFilters from "@/features/players/components/PlayerScores/PlayerScoreFilters"
import ScoreMap from "@/features/players/components/PlayerScores/ScoreMap"
import { usePlayerScoreFilters } from "@/features/players/hooks/usePlayerScoreFilters"
import {
  playerScoresOptions,
  type PlayerRanking,
} from "@/features/players/queries/ranking"

interface Props {
  guild: GuildExtended
  ranking: PlayerRanking
}

const PlayerScores = ({ guild, ranking }: Props) => {
  const [filters] = usePlayerScoreFilters()

  const {
    data: scores,
    isLoading,
    isFetching,
    isError,
  } = useQuery(playerScoresOptions(ranking, filters))

  const totalCount = scores?.totalCount
  const categories = guild.categories.filter(
    (category) => category.contextId === ranking.contextId,
  )

  return (
    <section aria-labelledby="player-scores">
      <div className="mb-3">
        <h2 id="player-scores" className="leading-none font-semibold">
          Ranked scores
        </h2>
        {isDefined(totalCount) && (
          <p className="text-sm text-muted-foreground">{totalCount} scores</p>
        )}
      </div>

      <RankedScoreList
        totalPages={scores?.totalPages}
        isLoading={isLoading}
        isFetching={isFetching}
        isError={isError}
        empty={
          <div className="flex flex-col items-center gap-2 py-10 text-muted-foreground">
            <Logs className="size-8 opacity-40" />
            <p className="text-sm font-medium">No scores match these filters</p>
          </div>
        }
      >
        {scores?.data?.map((score) => (
          <RankedScoreRow
            key={score.rankedScore.id}
            rankedScore={score.rankedScore}
            rankedMap={score.rankedMap}
            pointName={scorePoint(guild, score)?.name ?? "pts"}
          >
            <ScoreMap score={score} />
          </RankedScoreRow>
        ))}
      </RankedScoreList>

      <SidebarPortal title="Filters" icon={Filter}>
        <PlayerScoreFilters categories={categories} />
      </SidebarPortal>
    </section>
  )
}

export default PlayerScores
