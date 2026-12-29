import { Avatar } from "radix-ui"
import type { GuildId } from "@/client"
import { cn } from "@/lib/utils"
import { getCdnUrl } from "@/utils/url"

const graphemes = new Intl.Segmenter(undefined, { granularity: "grapheme" })

const getInitials = (name: string) => {
  const words = name.trim().split(/\s+/, 2)
  const perWord = words.length === 2 ? 1 : 2
  const letters = words.flatMap((word) =>
    Array.from(graphemes.segment(word), (part) => part.segment).slice(
      0,
      perWord,
    ),
  )

  return letters.join("").toUpperCase()
}

interface Props {
  guildId: GuildId
  name?: string | null
  className?: string
}

export const GuildAvatar = ({ guildId, name, className }: Props) => (
  <Avatar.Root
    aria-hidden
    className={cn(
      "grid size-10 shrink-0 place-items-center overflow-hidden rounded-lg",
      className,
    )}
  >
    <Avatar.Image
      src={getCdnUrl(`guilds/${guildId}/logo.jpg`)}
      alt=""
      className="size-full object-cover"
    />

    <Avatar.Fallback className="grid size-full place-items-center bg-muted text-xs font-semibold text-foreground">
      {name?.trim() ? getInitials(name) : `#${guildId}`}
    </Avatar.Fallback>
  </Avatar.Root>
)
