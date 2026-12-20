import { useQuery } from "@tanstack/react-query"
import { useParams } from "@tanstack/react-router"
import type { GuildContext } from "@/client"
import { getGuildExtendedOptions } from "@/client/@tanstack/react-query.gen"
import { defaultContextId } from "@/features/guilds/utils/navigation"

const toId = (value?: string) =>
  value === undefined || Number.isNaN(Number(value)) ? undefined : Number(value)

export const contextName = (context: GuildContext) =>
  context.info?.name || `Context #${context.id}`

export const useGuildRoute = () => {
  const params = useParams({ strict: false })
  const guildId = toId(params.guildId)
  const contextIdParam = toId(params.contextId)
  const isMapRoute = params.mapId !== undefined

  const { data: guild, isLoading } = useQuery({
    ...getGuildExtendedOptions({ path: { guildId: params.guildId ?? "" } }),
    enabled: guildId !== undefined,
    placeholderData: undefined,
  })

  const defaultId = defaultContextId(guild?.contexts)
  const contextId = contextIdParam ?? defaultId
  const context = guild?.contexts.find(
    (candidate) => candidate.id === contextId,
  )

  return {
    guildId,
    contextId,
    contextIdParam,
    defaultId,
    guild,
    context,
    isMapRoute,
    isLoading,
  }
}
