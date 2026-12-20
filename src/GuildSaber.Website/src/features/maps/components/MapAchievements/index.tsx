import { useQuery } from "@tanstack/react-query"
import { Info, Trophy } from "lucide-react"
import { useState, type ReactNode, type TouchEvent } from "react"
import type { AchievementSummary, Visible } from "@/client"
import {
  getCategoriesOptions,
  getMemberAchievementsProgressOptions,
} from "@/client/@tanstack/react-query.gen"
import { SidebarPortal } from "@/components/SideBar"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { useSession } from "@/features/auth/hooks/useSession"
import { isJoined } from "@/features/guilds/utils/membership"
import { MapAchievementsItem } from "@/features/maps/components/MapAchievements/MapAchievementsItem"
import { useMapContext } from "@/features/maps/contexts/mapContext"

const TYPE_GROUPS = [
  {
    type: "RankedMapList",
    title: "Map pool",
    hint: "Passes on ranked maps matching the category filter count.",
  },
  {
    type: "DiffStar",
    title: "Difficulty",
    hint: "Passes on maps within a difficulty star range count.",
  },
  {
    type: "AccStar",
    title: "Accuracy",
    hint: "Passes on maps within an accuracy star range count.",
  },
] as const

const Hint = ({ hint, children }: { hint: string; children: ReactNode }) => {
  const [open, setOpen] = useState(false)

  const handleTouchEnd = (e: TouchEvent) => {
    e.preventDefault()
    setOpen((v) => !v)
  }

  return (
    <Tooltip open={open} onOpenChange={setOpen}>
      <TooltipTrigger asChild onTouchEnd={handleTouchEnd}>
        {children}
      </TooltipTrigger>
      <TooltipContent>{hint}</TooltipContent>
    </Tooltip>
  )
}

const byType = (type: string) => (achievement: AchievementSummary) =>
  achievement.requirement.type === type

const byAchievementId = (id: number) => (item: Visible) =>
  item.achievement.id === id

const MapAchievements = () => {
  const map = useMapContext()
  const hasAchievements = Boolean(map?.achievements?.length)
  const { data: session } = useSession()

  const membership = session?.members.find(
    (member) => member.guildId === map?.guildId,
  )

  const { data: categories } = useQuery({
    ...getCategoriesOptions({ path: { guildId: String(map?.guildId) } }),
    enabled: hasAchievements,
    placeholderData: undefined,
  })

  const { data: progress } = useQuery({
    ...getMemberAchievementsProgressOptions({
      path: {
        contextId: String(map?.contextId),
        playerId: String(session?.player.id),
      },
    }),
    enabled: hasAchievements && isJoined(membership),
    placeholderData: undefined,
    gcTime: 0,
  })

  if (!map || !hasAchievements) {
    return null
  }

  return (
    <SidebarPortal title="Achievements" icon={Trophy}>
      <section
        aria-labelledby="map-achievements"
        className="flex flex-col gap-4"
      >
        <h2
          id="map-achievements"
          className="z-10 bg-background text-xs font-semibold tracking-wider text-muted-foreground uppercase max-lg:sr-only lg:sticky lg:-top-3 lg:-my-3 lg:py-3"
        >
          Achievements
        </h2>

        {TYPE_GROUPS.map(({ type, title, hint }) => {
          const achievements = map.achievements.filter(byType(type))

          return (
            achievements.length > 0 && (
              <div key={type} className="flex flex-col gap-2">
                <div className="flex items-center gap-1.5">
                  <h3 className="text-sm font-medium">{title}</h3>
                  <Hint hint={hint}>
                    <button
                      type="button"
                      aria-label={hint}
                      className="text-muted-foreground hover:text-foreground"
                    >
                      <Info className="size-3.5" />
                    </button>
                  </Hint>
                </div>

                <ul className="flex flex-col gap-2">
                  {achievements.map((achievement) => (
                    <MapAchievementsItem
                      key={achievement.id}
                      achievement={achievement}
                      progress={progress?.find(byAchievementId(achievement.id))}
                      categories={categories}
                    />
                  ))}
                </ul>
              </div>
            )
          )
        })}
      </section>
    </SidebarPortal>
  )
}

export default MapAchievements
