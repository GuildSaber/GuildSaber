import { linkOptions } from "@tanstack/react-router"
import type { GuildContext, RankedMapSimple } from "@/client"

export const defaultContextId = (contexts: GuildContext[] = []) => {
  const ids = contexts
    .map((context) => context.id)
    .filter((id) => id !== undefined)
  const defaultId = contexts.find((context) => context.type === "Default")?.id

  return defaultId ?? (ids.length ? Math.min(...ids) : undefined)
}

export const guildLink = (
  guildId: number,
  contextId?: number,
  defaultId?: number,
) => {
  const params = { guildId: String(guildId) }

  return contextId === undefined || contextId === defaultId
    ? linkOptions({ to: "/guilds/$guildId", params })
    : linkOptions({
        to: "/guilds/$guildId/contexts/$contextId",
        params: { ...params, contextId: String(contextId) },
      })
}

export const mapLink = (
  map: Pick<RankedMapSimple, "id" | "guildId" | "contextId">,
  defaultId?: number,
) => {
  const params = { guildId: String(map.guildId), mapId: map.id }

  return Number(map.contextId) === defaultId
    ? linkOptions({ to: "/guilds/$guildId/maps/$mapId", params })
    : linkOptions({
        to: "/guilds/$guildId/contexts/$contextId/maps/$mapId",
        params: { ...params, contextId: String(map.contextId) },
      })
}

export const contextSearch = (search: Record<string, unknown>) => {
  const next = { ...search }
  delete next.page
  delete next.categories
  delete next.matchAnyCategory

  return next
}
