import { Link } from "@tanstack/react-router"
import { ArrowUpRight } from "lucide-react"
import { isDefined } from "remeda"
import type { GuildContext, Member, PlayerExtended } from "@/client"
import ContextSelector, {
  ContextBar,
} from "@/features/guilds/components/ContextSelector"
import { guildLink } from "@/features/guilds/utils/navigation"
import PlayerGuildSelector from "@/features/players/components/PlayerGuildSelector"
import { useSelectPlayerRanking } from "@/features/players/hooks/useSelectPlayerRanking"

interface Props {
  playerId: number
  viewer: PlayerExtended | null
  members: Member[]
  guildId: number
  contexts?: GuildContext[]
  contextId?: number
  defaultId?: number
}

const PlayerRankingBar = ({
  playerId,
  viewer,
  members,
  guildId,
  contexts = [],
  contextId,
  defaultId,
}: Props) => {
  const { selectRanking, isSwitching } = useSelectPlayerRanking(
    playerId,
    viewer,
  )

  return (
    <ContextBar isPending={isSwitching}>
      <PlayerGuildSelector
        members={members}
        selectedId={guildId}
        compact={contexts.length > 1}
        onSelect={selectRanking}
      />
      {isDefined(contextId) && (
        <ContextSelector
          contexts={contexts}
          selectedId={contextId}
          onSelect={(id) => selectRanking(guildId, id)}
        />
      )}
      <Link
        {...guildLink(guildId, contextId, defaultId)}
        className="ml-auto inline-flex min-h-11 min-w-11 shrink-0 items-center justify-center gap-1 rounded-sm text-sm text-muted-foreground hover:text-foreground hover:underline"
      >
        <span className="max-sm:sr-only">View guild</span>
        <ArrowUpRight aria-hidden className="size-4" />
      </Link>
    </ContextBar>
  )
}

export default PlayerRankingBar
