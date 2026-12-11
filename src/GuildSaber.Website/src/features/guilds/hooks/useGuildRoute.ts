import type { GuildContext } from "@/client"
import { getGuildExtendedOptions } from "@/client/@tanstack/react-query.gen"
import { useQuery } from "@tanstack/react-query"
import { useParams } from "react-router"

const toId = (value?: string) => (value === undefined || Number.isNaN(Number(value)) ? undefined : Number(value))

export const contextName = (context: GuildContext) => context.info?.name || `Context #${context.id}`

export const defaultContextId = (contexts: GuildContext[] = []) => {
  const ids = contexts.map((context) => context.id).filter((id) => id !== undefined)
  const defaultId = contexts.find((context) => context.type === "Default")?.id

  return defaultId ?? (ids.length ? Math.min(...ids) : undefined)
}

export const contextPath = (guildId: number | string, contextId?: number | string, defaultId?: number) =>
  contextId === undefined || Number(contextId) === defaultId
    ? `/guilds/${guildId}`
    : `/guilds/${guildId}/contexts/${contextId}`

export const useGuildRoute = () => {
  const params = useParams()
  const guildId = toId(params.guildId)
  const contextIdParam = toId(params.contextId)
  const isMapRoute = params.mapId !== undefined

  const { data: guild, isLoading } = useQuery({
    ...getGuildExtendedOptions({ path: { guildId: params.guildId ?? "" } }),
    enabled: guildId !== undefined,
  })

  const defaultId = defaultContextId(guild?.contexts)
  const contextId = contextIdParam ?? defaultId
  const context = guild?.contexts.find((candidate) => candidate.id === contextId)
  const basePath = guildId === undefined ? undefined : contextPath(guildId, contextId, defaultId)

  return { guildId, contextId, contextIdParam, defaultId, guild, context, basePath, isMapRoute, isLoading }
}
