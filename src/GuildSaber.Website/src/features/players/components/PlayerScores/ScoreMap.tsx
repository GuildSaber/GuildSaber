import { Link } from "@tanstack/react-router"
import { Sparkles, Star } from "lucide-react"
import type { RankedScoreWithRankedMap } from "@/client"
import Image from "@/components/Image"
import { Badge } from "@/components/ui/badge"
import { getMapCover } from "@/features/maps/utils/beatsaver"
import { MAP_DIFFICULTY } from "@/features/maps/utils/constants"
import { scoreVersion } from "@/features/maps/utils/score"
import { displayName } from "@/utils/displayName"

interface Props {
  score: RankedScoreWithRankedMap
}

const ScoreMap = ({ score: { rankedMap, rankedScore } }: Props) => {
  const version = scoreVersion(rankedMap, rankedScore)
  const song = version?.song ?? rankedMap.versions.at(0)?.song
  const difficulty = version && MAP_DIFFICULTY[version.difficulty.difficulty]

  return (
    <Link
      to="/maps/$mapId"
      params={{ mapId: rankedMap.id }}
      search={{ point: String(rankedScore.pointId) }}
      className="group flex min-w-0 flex-1 items-center gap-3 rounded-lg focus-visible:outline-ring"
    >
      <div className="relative size-12 shrink-0 md:size-14">
        <Image
          src={song && getMapCover(song.hash)}
          alt=""
          className="size-12 rounded object-cover md:size-14"
        />
        {difficulty && (
          <span
            className="absolute -right-1.5 -bottom-1 rounded px-1 text-xs text-white"
            style={{ backgroundColor: difficulty.color }}
          >
            {difficulty.short}
          </span>
        )}
      </div>
      <div className="@container min-w-0 flex-1">
        <div className="truncate text-blue-400 group-hover:underline">
          {displayName(song?.info.name, `Map #${rankedMap.id}`)}
        </div>
        <p className="truncate text-xs text-muted-foreground">
          {song
            ? [song.info.authorName, song.info.mapperName]
                .filter(Boolean)
                .join(" / ")
            : "Map version unavailable"}
        </p>
        <div className="mt-1 flex flex-wrap gap-1.5 tabular-nums">
          <Badge
            variant="outline"
            title="Difficulty stars"
            className="rounded border-amber-600/30 bg-amber-500/10 px-1.5 py-0 font-semibold text-amber-900 dark:text-amber-400"
          >
            <Star aria-hidden className="fill-current" />
            <span className="sr-only">Difficulty stars</span>
            <span
              aria-hidden
              className="text-[11px] font-medium opacity-80 @max-[10.5rem]:hidden"
            >
              Diff
            </span>
            {rankedMap.rating.diffStar}
          </Badge>
          <Badge
            variant="outline"
            title="Accuracy stars"
            className="rounded border-teal-600/30 bg-teal-500/10 px-1.5 py-0 font-semibold text-teal-900 dark:text-teal-400"
          >
            <Sparkles aria-hidden className="fill-current" />
            <span className="sr-only">Accuracy stars</span>
            <span
              aria-hidden
              className="text-[11px] font-medium opacity-80 @max-[10.5rem]:hidden"
            >
              Acc
            </span>
            {Number(rankedMap.rating.accStar).toFixed(2)}
          </Badge>
        </div>
      </div>
    </Link>
  )
}

export default ScoreMap
