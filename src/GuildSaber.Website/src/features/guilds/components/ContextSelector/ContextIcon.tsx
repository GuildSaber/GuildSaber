import type { GuildContext } from "@/client"
import { Layers, Trophy } from "lucide-react"

interface Props {
  context: GuildContext
  className?: string
}

const ContextIcon = ({ context, className }: Props) =>
  context.type === "Tournament" ? (
    <Trophy aria-hidden="true" className={className} />
  ) : (
    <Layers aria-hidden="true" className={className} />
  )

export default ContextIcon
