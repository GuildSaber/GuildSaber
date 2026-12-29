import { Check } from "lucide-react"
import { isDefined } from "remeda"
import { Progress } from "@/components/ui/progress"

const compact = new Intl.NumberFormat("en", {
  notation: "compact",
  maximumFractionDigits: 1,
})

const ProgressBar = ({
  current,
  required,
  color,
}: {
  current: number
  required: number
  color: string
}) => {
  const value = Math.min(current, required)
  const percent = (value / required) * 100

  return (
    <div className="flex items-center gap-2">
      <Progress
        value={percent}
        indicatorColor={color}
        className="h-1.5 flex-1 bg-foreground/10"
      />
      <span className="shrink-0 text-[11px] text-muted-foreground tabular-nums">
        {compact.format(value)} / {compact.format(required)}
      </span>
    </div>
  )
}

interface MapAchievementsProgressProps {
  earned?: boolean
  earnedXp: number
  current?: number
  required: number
  color: string
}

export const MapAchievementsProgress = ({
  earned,
  earnedXp,
  current,
  required,
  color,
}: MapAchievementsProgressProps) => {
  if (earned) {
    return (
      <p className="flex items-center gap-1 text-[11px] text-emerald-400">
        <Check aria-hidden className="size-3" /> Completed
        {earnedXp > 0 && (
          <span className="text-muted-foreground">
            +{compact.format(earnedXp)} XP
          </span>
        )}
      </p>
    )
  }

  if (required === 0 && !isDefined(current)) {
    return null
  }

  if (!isDefined(current) || required === 0) {
    const count = current ?? required

    return (
      <p className="text-[11px] text-muted-foreground">
        {compact.format(count)} pass{count === 1 ? "" : "es"}
      </p>
    )
  }

  return <ProgressBar current={current} required={required} color={color} />
}
