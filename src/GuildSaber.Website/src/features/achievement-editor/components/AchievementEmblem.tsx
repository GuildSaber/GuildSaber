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
import { memo, useState, type CSSProperties } from "react"
import type { GraphAchievement } from "@/features/achievement-editor/graph/graphLayout"
import { cn } from "@/lib/utils"
import { decimalToHex } from "@/utils/color"
import "./achievementEmblem.css"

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

export const AchievementEmblem = memo(function AchievementEmblem({
  achievement,
  checkpoint,
  size = 44,
  coverAvailability,
  coverUrl,
}: {
  achievement: GraphAchievement
  checkpoint?: number
  size?: number
  coverUrl?: string
  coverAvailability?: Map<string, boolean>
}) {
  const source = coverAvailability ? coverUrl : achievement.coverUrl
  const color = Number(achievement.color)
  const Icon = achievement.requirementType
    ? requirementIcons[achievement.requirementType]
    : Trophy

  return (
    <span
      className="achievement-graph-emblem"
      data-milestone={achievement.requirementType === "Milestone"}
      style={
        {
          "--achievement-color": Number.isInteger(color)
            ? decimalToHex(color)
            : undefined,
          "--graph-emblem-size": `${size}px`,
        } as CSSProperties
      }
    >
      <span className="achievement-graph-emblem-rim">
        <span className="achievement-graph-emblem-face">
          <Icon aria-hidden="true" className="size-5" strokeWidth={1.75} />
        </span>
      </span>
      {source && (
        <GraphCover
          key={source}
          source={source}
          availability={coverAvailability}
        />
      )}
      {achievement.hidden && (
        <span
          className="achievement-graph-hidden"
          title="Hidden until earned"
          role="img"
          aria-label="Hidden until earned"
        >
          <EyeOff className="size-2.5" />
        </span>
      )}
      {achievement.excludeFromRankedMaps && (
        <span
          className="achievement-graph-excluded"
          title="Hidden on ranked maps"
          role="img"
          aria-label="Hidden on ranked maps"
        >
          <MapPinOff className="size-2.5" />
        </span>
      )}
      {checkpoint !== undefined && (
        <span className="achievement-graph-checkpoint">{checkpoint}</span>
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
        "achievement-graph-line-logo relative grid size-8 shrink-0 place-items-center text-(--graph-line)",
        className,
      )}
      aria-hidden="true"
    >
      <Route className="size-5" />
      {coverUrl && (
        <GraphCover
          key={coverUrl}
          source={coverUrl}
          availability={coverAvailability}
        />
      )}
    </span>
  )
}

function GraphCover({
  source,
  availability,
}: {
  source: string
  availability?: Map<string, boolean>
}) {
  const [status, setStatus] = useState(() =>
    availability?.get(source) === false ? "failed" : "loading",
  )

  function showFallback() {
    availability?.set(source, false)
    setStatus("failed")
  }

  if (status === "failed") {
    return null
  }

  return (
    <img
      src={source}
      alt=""
      className="achievement-graph-emblem-cover"
      data-loaded={status === "loaded"}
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
  )
}
