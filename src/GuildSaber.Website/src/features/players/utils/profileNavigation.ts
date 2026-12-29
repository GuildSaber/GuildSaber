import { isDefined } from "remeda"
import type { Member } from "@/client"

export const profileGuildId = (
  members: Array<Pick<Member, "guildId">>,
  requested?: string,
) =>
  members.find(({ guildId }) => String(guildId) === requested)?.guildId ??
  members[0]?.guildId

// An invalid guild or context invalidates category IDs. An explicit default only needs a shorter URL.
export const profileRedirect = (
  search: { guild?: string; context?: string },
  guildId: number | undefined,
  contexts?: { activeId?: number; defaultId?: number },
) => {
  const hasContext = isDefined(search.context)
  const staleGuild =
    isDefined(search.guild) && search.guild !== guildId?.toString()
  const staleContext =
    hasContext && (!search.guild || (contexts && !isDefined(contexts.activeId)))
  const explicitDefault =
    hasContext && contexts && contexts.activeId === contexts.defaultId

  if (staleGuild || staleContext) {
    return { guild: staleGuild ? undefined : search.guild, resetFilters: true }
  }

  if (explicitDefault) {
    return { guild: search.guild, resetFilters: false }
  }
}
