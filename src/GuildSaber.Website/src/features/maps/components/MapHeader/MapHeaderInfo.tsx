import { Sparkles, Star } from "lucide-react"
import type { RankedMap } from "@/client"
import { Badge } from "@/components/Badge"
import {
  CategoryBadge,
  useMapCategories,
} from "@/features/maps/components/MapHeader/MapHeaderCategories"
import { MAP_DIFFICULTY } from "@/features/maps/utils/constants"

const MAP_GAME_MODE: Record<string, string> = {
  OneSaber: "One Saber",
  NoArrows: "No Arrows",
  "90Degree": "90°",
  "360Degree": "360°",
}

interface Props {
  map: RankedMap
}

export const MapHeaderInfo = ({ map }: Props) => {
  const [{ song, difficulty: diffKey }] = map.versions
  const { authorName, mapperName } = song.info
  const difficulty = MAP_DIFFICULTY[diffKey.difficulty]
  const gameMode = MAP_GAME_MODE[diffKey.gameMode] ?? diffKey.gameMode

  const mapCategories = useMapCategories(map)

  return (
    <div className="flex flex-col items-center gap-1 text-center xs:items-start xs:text-left">
      <h1 className="flex flex-wrap items-baseline justify-center gap-x-2 xs:justify-start">
        <span className="line-clamp-2 text-base font-bold md:text-2xl">
          {song.info.name}
        </span>
        {authorName && (
          <span className="line-clamp-1 text-sm md:text-lg">
            <span className="text-foreground/70">By</span> {authorName}
          </span>
        )}
      </h1>

      <p className="line-clamp-1 text-xs text-foreground/70 md:text-sm">
        mapped by <span className="text-foreground">{mapperName}</span>
      </p>

      <div className="mt-2 flex flex-wrap items-center justify-center gap-1.5 xs:justify-start md:gap-2">
        <Badge
          className="font-bold text-white"
          style={{
            backgroundColor: difficulty.color,
            borderColor: difficulty.color,
          }}
        >
          {difficulty.long}
        </Badge>

        {diffKey.gameMode !== MAP_GAME_MODE.Standard && (
          <Badge className="font-bold text-muted-foreground">{gameMode}</Badge>
        )}

        <Badge className="border-amber-800 bg-amber-800/10 text-amber-900 dark:border-amber-400 dark:bg-amber-400/20 dark:text-amber-400">
          {map.rating.diffStar} <Star className="size-3 md:size-4" />
        </Badge>

        <Badge className="border-teal-800 bg-teal-800/10 text-teal-900 dark:border-teal-400 dark:bg-teal-400/20 dark:text-teal-400">
          {Number(map.rating.accStar).toFixed(2)}
          <Sparkles className="size-3 md:size-4" />
        </Badge>

        {mapCategories?.map((category, index) => (
          <CategoryBadge
            key={`${category.id}-${index}`}
            category={category}
            className="hidden md:flex"
          />
        ))}

        {mapCategories?.length === 1 && (
          <CategoryBadge category={mapCategories[0]} className="md:hidden" />
        )}
      </div>

      {mapCategories && mapCategories.length > 1 && (
        <div className="mt-2 flex flex-wrap justify-center gap-1.5 md:hidden">
          {mapCategories.map((category, index) => (
            <CategoryBadge
              key={`${category.id}-${index}`}
              category={category}
            />
          ))}
        </div>
      )}
    </div>
  )
}
