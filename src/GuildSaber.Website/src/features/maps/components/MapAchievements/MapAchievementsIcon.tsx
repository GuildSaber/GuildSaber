import { Trophy } from "lucide-react"
import { useState } from "react"
import { cn } from "@/lib/utils"
import { getCdnUrl } from "@/utils/url"

export const MapAchievementsIcon = ({
  id,
  color,
  className,
}: {
  id: number
  color: string
  className?: string
}) => {
  const [hasCover, setHasCover] = useState(true)

  const handleError = () => setHasCover(false)

  return (
    <div
      className={cn(
        "grid size-10 shrink-0 place-items-center overflow-hidden rounded-md",
        !hasCover && "border",
        className,
      )}
      style={
        hasCover
          ? undefined
          : { borderColor: color, backgroundColor: `${color}22` }
      }
    >
      {hasCover ? (
        <img
          src={getCdnUrl(`achievements/${id}/cover.png`)}
          alt=""
          onError={handleError}
          className="size-full object-cover"
        />
      ) : (
        <Trophy aria-hidden className="size-4" style={{ color }} />
      )}
    </div>
  )
}
