import { Info } from "lucide-react"
import type { Category, MemberAchievementProgress } from "@/client"
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover"
import { CheckpointVisibility } from "@/features/achievement-editor/utils/achievementTypes"
import {
  equilibriumDots,
  skillEquilibrium,
} from "@/features/players/utils/skillEquilibrium"
import { cn } from "@/lib/utils"
import { decimalToHex } from "@/utils/color"

const number = new Intl.NumberFormat("en", { maximumFractionDigits: 2 })

interface Props {
  categories: Category[]
  contextId: number
  progress: MemberAchievementProgress
}

const SkillEquilibrium = ({ categories, contextId, progress }: Props) => {
  const summary = skillEquilibrium(categories, contextId, progress)

  if (!summary) {
    return null
  }

  const { average, equilibrium, levels } = summary
  const filled = equilibriumDots(equilibrium)

  const current = progress.mainLine?.current
  const accent =
    current?.type === CheckpointVisibility.Visible
      ? `color-mix(in oklch, var(--foreground) 60%, ${decimalToHex(Number(current.achievement.info.color))})`
      : undefined

  return (
    <Popover>
      <PopoverTrigger className="grid w-full cursor-pointer grid-cols-[auto_auto] items-center justify-between gap-y-1 rounded-lg p-2 text-left tabular-nums transition-colors outline-none hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring data-[state=open]:bg-accent sm:w-auto sm:grid-cols-1 sm:justify-items-center">
        <span className="flex items-center gap-1.5 text-sm font-medium">
          Skill Equilibrium
          <Info aria-hidden className="size-3.5 text-muted-foreground" />
        </span>
        <span
          className="flex items-center gap-2 max-sm:row-span-2 max-sm:flex-col-reverse max-sm:gap-1"
          style={{ color: accent }}
        >
          <span aria-hidden className="flex gap-1">
            {Array.from({ length: 5 }, (_, index) => (
              <span
                key={index}
                className={cn(
                  "size-2 rounded-full bg-current",
                  index >= filled && "opacity-25",
                )}
              />
            ))}
          </span>
          <span className="text-lg leading-tight font-bold">
            {number.format(equilibrium)}%
          </span>
        </span>
        <span className="text-xs text-muted-foreground">
          Avg level {number.format(average)}
        </span>
      </PopoverTrigger>
      <PopoverContent
        aria-label="Skill Equilibrium details"
        collisionPadding={12}
        className="max-h-(--radix-popover-content-available-height) max-w-[calc(100vw-1.5rem)] space-y-3 overflow-y-auto text-sm"
      >
        <p className="text-muted-foreground">
          The closer the category levels are to each other, the higher the
          percentage. Equal levels give 100%.
        </p>
        <dl className="space-y-1.5">
          {levels.map(({ name, level }) => (
            <div key={name} className="flex justify-between gap-3">
              <dt className="min-w-0 wrap-anywhere">{name}</dt>
              <dd className="shrink-0 font-medium tabular-nums">Lvl {level}</dd>
            </div>
          ))}
        </dl>
      </PopoverContent>
    </Popover>
  )
}

export default SkillEquilibrium
