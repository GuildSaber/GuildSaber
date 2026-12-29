import { ChevronDown, LockKeyhole, Trophy } from "lucide-react"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import { CheckpointVisibility } from "@/features/achievement-editor/utils/achievementTypes"
import { MapAchievementsIcon } from "@/features/maps/components/MapAchievements/MapAchievementsIcon"
import {
  AchievementDetails,
  CheckpointBar,
} from "@/features/players/components/PlayerAchievements/AchievementDetails"
import {
  describeTile,
  type ProfileTile,
} from "@/features/players/utils/checkpointProgress"
import { cn } from "@/lib/utils"
import { decimalToHex } from "@/utils/color"

const AchievementTile = (props: ProfileTile) => {
  const {
    current,
    next,
    xpStart,
    headline,
    subtitle,
    achievement,
    title,
    hasDetails,
  } = describeTile(props)

  const color = achievement && decimalToHex(Number(achievement.info.color))
  const titleColor =
    color && `color-mix(in oklch, var(--foreground) 60%, ${color})`

  const FallbackIcon = current || next ? LockKeyhole : Trophy
  const size = headline ? "size-16 rounded-xl sm:size-20" : "size-10"
  const layout =
    "flex w-full min-w-0 items-center gap-3 rounded-lg p-2 text-left"

  const content = (
    <>
      {achievement && color ? (
        <MapAchievementsIcon
          key={achievement.id}
          id={achievement.id}
          color={color}
          className={cn(size, headline && "lg:[&>svg]:size-10")}
        />
      ) : (
        <div
          className={cn(
            "grid shrink-0 place-items-center rounded-md border border-dashed text-muted-foreground",
            size,
          )}
        >
          <FallbackIcon
            aria-hidden
            className={headline ? "size-7" : "size-4"}
          />
        </div>
      )}

      <div className="min-w-0 flex-1">
        <p
          style={{ color: titleColor }}
          className={cn(
            "truncate text-sm font-semibold",
            headline && "text-xl font-bold sm:text-2xl",
          )}
        >
          {title}
        </p>
        <p
          className={cn(
            "truncate text-xs text-muted-foreground",
            headline && "text-sm",
          )}
        >
          {subtitle}
        </p>
        {headline && next?.type === CheckpointVisibility.Visible && (
          <div className="mt-1.5">
            <CheckpointBar
              checkpoint={next}
              xpStart={xpStart}
              showName={Boolean(current)}
            />
          </div>
        )}
      </div>
    </>
  )

  if (!hasDetails) {
    return <div className={layout}>{content}</div>
  }

  return (
    <Popover>
      <PopoverTrigger
        className={cn(
          layout,
          "group cursor-pointer transition-colors outline-none hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring data-[state=open]:bg-accent",
        )}
      >
        {content}
        <ChevronDown
          aria-hidden
          className="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
        />
      </PopoverTrigger>
      <PopoverContent
        aria-label={`${title} details`}
        align="start"
        collisionPadding={12}
        className="max-h-(--radix-popover-content-available-height) max-w-[calc(100vw-1.5rem)] divide-y overflow-y-auto p-0 text-xs wrap-anywhere"
      >
        {current && <AchievementDetails checkpoint={current} />}
        {next && (
          <AchievementDetails checkpoint={next} xpStart={xpStart} next />
        )}
      </PopoverContent>
    </Popover>
  )
}

export default AchievementTile
