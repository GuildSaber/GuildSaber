import { isDefined } from "remeda"
import type { Category, MemberAchievementProgress, Player } from "@/client"
import Flag from "@/components/Flag"
import HeaderBackdrop from "@/components/HeaderBackdrop"
import Image from "@/components/Image"
import { Skeleton } from "@/components/ui/skeleton"
import AchievementTile from "@/features/players/components/PlayerAchievements/AchievementTile"
import PlayerStats from "@/features/players/components/PlayerHeader/PlayerStats"
import SkillEquilibrium from "@/features/players/components/PlayerHeader/SkillEquilibrium"
import { displayName } from "@/utils/displayName"

interface Props {
  player: Player
  contextId?: number
  categories?: Category[]
  progress?: MemberAchievementProgress | null
  loadingProgress: boolean
}

const PlayerHeader = ({
  player,
  contextId,
  categories,
  progress,
  loadingProgress,
}: Props) => {
  const { username, avatarUrl, country } = player.playerInfo

  return (
    <header className="isolate flex flex-wrap items-center gap-4">
      {avatarUrl && (
        <HeaderBackdrop src={avatarUrl} className="h-64 mask-b-from-0%" />
      )}

      <div className="grid min-w-0 flex-1 basis-80 grid-cols-[auto_minmax(0,1fr)] items-center gap-x-4 gap-y-3">
        <div className="sm:row-span-2">
          <Image
            src={avatarUrl}
            alt=""
            className="size-16 rounded-xl object-cover sm:size-24"
          />
        </div>
        <h1 className="flex min-w-0 items-center gap-2 text-xl font-bold sm:self-end md:text-2xl">
          <Flag code={country} className="w-6 shrink-0" />
          <span className="truncate">
            {displayName(username, `Player #${player.id}`)}
          </span>
        </h1>

        {isDefined(contextId) && (
          <PlayerStats
            contextId={contextId}
            playerId={player.id}
            trophies={progress?.trophies}
          />
        )}
      </div>

      {loadingProgress && (
        <Skeleton className="h-20 w-full rounded-xl sm:w-72" />
      )}
      {progress && categories && isDefined(contextId) && (
        <SkillEquilibrium
          key={contextId}
          categories={categories}
          contextId={contextId}
          progress={progress}
        />
      )}
      {progress?.mainLine && (
        <div className="w-full sm:w-80">
          <AchievementTile line={progress.mainLine} />
        </div>
      )}
    </header>
  )
}

export default PlayerHeader
