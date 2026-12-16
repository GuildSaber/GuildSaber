import type { GuildId } from "@/client"
import { cn } from "@/lib/utils"
import { getCdnUrl } from "@/utils/url"
import { Avatar } from "radix-ui"

const getInitials = (name: string) => {
  const words = name.trim().split(/\s+/, 2)
  const letters = words.length === 2 ? words.map((word) => [...word][0]) : [...name].slice(0, 2)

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
    className={cn("grid size-10 shrink-0 place-items-center overflow-hidden rounded-lg", className)}
  >
    <Avatar.Image src={getCdnUrl(`guilds/${guildId}/logo.jpg`)} alt="" className="size-full object-cover" />

    <Avatar.Fallback className="bg-muted text-foreground grid size-full place-items-center text-xs font-semibold">
      {name?.trim() ? getInitials(name) : `#${guildId}`}
    </Avatar.Fallback>
  </Avatar.Root>
)
