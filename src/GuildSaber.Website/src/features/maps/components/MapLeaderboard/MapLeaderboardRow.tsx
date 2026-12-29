import { Link } from "@tanstack/react-router"
import type { RankedMap, RankedScoreWithPlayer } from "@/client"
import Flag from "@/components/Flag"
import Image from "@/components/Image"
import { playerLink } from "@/features/guilds/utils/navigation"
import { RankedScoreRow } from "@/features/maps/components/RankedScoreList/RankedScoreRow"
import { displayName } from "@/utils/displayName"

interface Props {
  rankedMap: RankedMap
  score: RankedScoreWithPlayer
  pointName: string
  defaultId?: number
}

export const MapLeaderboardRow = ({
  rankedMap,
  score: { rankedScore, player },
  pointName,
  defaultId,
}: Props) => {
  const { username, country, avatarUrl } = player.playerInfo
  const link = playerLink(player.id, rankedMap, defaultId)

  return (
    <RankedScoreRow
      rankedMap={rankedMap}
      rankedScore={rankedScore}
      pointName={pointName}
    >
      <Link
        {...link}
        className="flex min-w-0 flex-1 items-center gap-2 rounded-lg hover:underline focus-visible:outline-ring max-md:min-h-11"
      >
        <Image
          src={avatarUrl}
          alt=""
          className="size-6 shrink-0 rounded-lg object-cover md:size-8"
        />
        <Flag code={country} className="h-3.5 w-5 shrink-0 object-cover" />
        <span className="truncate font-medium">
          {displayName(username, `Player #${player.id}`)}
        </span>
      </Link>
    </RankedScoreRow>
  )
}
