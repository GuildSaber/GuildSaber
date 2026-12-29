import {
  Crosshair,
  EyeOff,
  Flag,
  ListMusic,
  MapPinOff,
  Mountain,
  Route,
  Trophy,
  Zap,
} from "lucide-react"
import { memo, useState, type ReactNode } from "react"
import { isDefined } from "remeda"
import type { GraphAchievement } from "@/features/achievement-editor/graph/graphLayout"
import { Badge } from "@/components/ui/badge"
import { RequirementType } from "@/features/achievement-editor/utils/achievementTypes"
import { cn } from "@/lib/utils"
import { decimalToHex } from "@/utils/color"

const requirementIcons = {
  AccStar: Crosshair,
  DiffStar: Mountain,
  Milestone: Flag,
  RankedMapList: ListMusic,
  XpThreshold: Zap,
} satisfies Record<
  NonNullable<GraphAchievement["requirementType"]>,
  typeof Trophy
>

const statusBadge = "absolute h-4.5 min-w-4.5 border-current bg-card p-0"

export const AchievementEmblem = memo(function AchievementEmblem({
  achievement,
  checkpoint,
  size = 44,
  coverAvailability,
  coverUrl,
  className,
}: {
  achievement: GraphAchievement
  checkpoint?: number
  size?: number
  coverUrl?: string
  className?: string
  coverAvailability?: Map<string, boolean>
}) {
  const source = coverAvailability ? coverUrl : achievement.coverUrl
  const color = Number(achievement.color)
  const Icon = achievement.requirementType
    ? requirementIcons[achievement.requirementType]
    : Trophy

  const isMilestone = achievement.requirementType === RequirementType.Milestone

  return (
    <span
      className={cn(
        "relative inline-grid shrink-0 place-items-center",
        className,
      )}
      style={{ width: size, height: size }}
    >
      <GraphCover key={source} source={source} availability={coverAvailability}>
        <svg
          aria-hidden
          viewBox="0 0 48 48"
          className={cn(
            "absolute inset-0 size-full fill-current/20 stroke-current stroke-2",
            isMilestone ? "text-graph-milestone" : "text-graph-prerequisite",
          )}
          style={{
            color: Number.isInteger(color) ? decimalToHex(color) : undefined,
          }}
        >
          {isMilestone ? (
            <path
              d="M 11 5 H 37 L 44 12 V 27 L 38 37 L 24 45 L 10 37 L 4 27 V 12 Z"
              strokeLinejoin="round"
              className="stroke-graph-milestone"
            />
          ) : (
            <circle cx="24" cy="24" r="23" />
          )}
        </svg>
        <Icon
          aria-hidden
          className={cn(
            "relative size-5 text-foreground",
            isMilestone && "-translate-y-0.5",
          )}
          strokeWidth={1.75}
        />
      </GraphCover>
      {achievement.hidden && (
        <Badge
          variant="outline"
          className={cn(
            statusBadge,
            "top-px right-[calc(100%-7px)] text-muted-foreground",
          )}
          title="Hidden until earned"
          role="img"
          aria-label="Hidden until earned"
        >
          <EyeOff className="size-3" />
        </Badge>
      )}
      {achievement.excludeFromRankedMaps && (
        <Badge
          variant="outline"
          className={cn(
            statusBadge,
            "right-[calc(100%-7px)] bottom-px text-foreground",
          )}
          title="Hidden on ranked maps"
          role="img"
          aria-label="Hidden on ranked maps"
        >
          <MapPinOff className="size-3" />
        </Badge>
      )}
      {isDefined(checkpoint) && (
        <Badge
          variant="outline"
          className={cn(
            statusBadge,
            "top-px left-[calc(100%-7px)] px-1 text-[10px] leading-none font-bold text-graph-line tabular-nums",
          )}
        >
          {checkpoint}
        </Badge>
      )}
    </span>
  )
})

export function LineEmblem({
  coverUrl,
  coverAvailability,
  className,
}: {
  coverUrl?: string
  coverAvailability?: Map<string, boolean>
  className?: string
}) {
  return (
    <span
      className={cn(
        "relative grid size-8 shrink-0 place-items-center text-graph-line",
        className,
      )}
      aria-hidden="true"
    >
      <GraphCover
        key={coverUrl}
        source={coverUrl}
        availability={coverAvailability}
      >
        <Route className="size-5" />
      </GraphCover>
    </span>
  )
}

function GraphCover({
  source,
  availability,
  children,
}: {
  source?: string
  availability?: Map<string, boolean>
  children: ReactNode
}) {
  const [status, setStatus] = useState(() =>
    source && availability?.get(source) === false ? "failed" : "loading",
  )

  if (!source || status === "failed") {
    return children
  }

  const showFallback = () => {
    availability?.set(source, false)
    setStatus("failed")
  }

  return (
    <>
      {status === "loading" && children}
      <img
        src={source}
        alt=""
        className={cn(
          "absolute inset-0 size-full object-contain",
          status === "loading" && "opacity-0",
        )}
        draggable={false}
        loading="lazy"
        decoding="async"
        onLoad={async ({ currentTarget }) => {
          try {
            await currentTarget.decode()
            availability?.set(source, true)
            setStatus("loaded")
          } catch {
            if (currentTarget.isConnected) {
              showFallback()
            }
          }
        }}
        onError={showFallback}
      />
    </>
  )
}
