import { Layers, Trophy } from "lucide-react"
import type { GuildContext } from "@/client"
import { ContextType } from "@/features/guilds/utils/navigation"

interface Props {
  context: GuildContext
  className?: string
}

const ContextIcon = ({ context, className }: Props) =>
  context.type === ContextType.Tournament ? (
    <Trophy aria-hidden="true" className={className} />
  ) : (
    <Layers aria-hidden="true" className={className} />
  )

export default ContextIcon
