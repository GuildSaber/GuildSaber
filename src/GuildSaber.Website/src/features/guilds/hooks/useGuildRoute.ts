import { useQuery } from "@tanstack/react-query"
import { useParams, useSearch } from "@tanstack/react-router"
import { isDefined } from "remeda"
import type { GuildContext } from "@/client"
import { guildOptions } from "@/features/guilds/queries/guild"
import { defaultContextId } from "@/features/guilds/utils/navigation"
import { displayName } from "@/utils/displayName"

const toId = (value?: string) =>
  !isDefined(value) || Number.isNaN(Number(value)) ? undefined : Number(value)

export const contextName = (context: GuildContext) =>
  displayName(context.info?.name, `Context #${context.id}`)

export const useGuildRoute = () => {
  const { guildId, contextId } = useParams({ strict: false })
  const context = useSearch({
    strict: false,
    select: (search) => search.context,
  })

  return useGuildContext(
    toId(guildId),
    guildId ? toId(contextId ?? context) : undefined,
  )
}

export const useGuildContext = (guildId?: number, contextIdParam?: number) => {
  const {
    data: guild,
    isLoading,
    error,
    refetch,
  } = useQuery(guildOptions(guildId))

  const defaultId = defaultContextId(guild?.contexts)
  const contextId = contextIdParam ?? defaultId
  const context = guild?.contexts.find(
    (candidate) => candidate.id === contextId,
  )

  return {
    guildId,
    contextId,
    defaultId,
    guild,
    context,
    isLoading,
    error,
    refetch,
  }
}
