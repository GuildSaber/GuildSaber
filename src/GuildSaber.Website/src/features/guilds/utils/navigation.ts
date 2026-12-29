import { linkOptions } from "@tanstack/react-router"
import { firstBy, isDefined, omit } from "remeda"
import type { EContextType, GuildContext } from "@/client"

export const ContextType = {
  Default: "Default",
  Tournament: "Tournament",
  Temporary: "Temporary",
  Custom: "Custom",
} as const satisfies { [Type in EContextType]: Type }

export const defaultContextId = (contexts: GuildContext[] = []) =>
  contexts.find((context) => context.type === ContextType.Default)?.id ??
  firstBy(contexts, (context) => context.id ?? Infinity)?.id

const contextParam = (id?: number | string, defaultId?: number) =>
  isDefined(id) && Number(id) !== defaultId ? String(id) : undefined

export const guildLink = (
  guildId: number,
  contextId?: number,
  defaultId?: number,
) =>
  linkOptions({
    to: "/guilds/$guildId",
    params: { guildId: String(guildId) },
    search: { context: contextParam(contextId, defaultId) },
  })

export const playerLink = (
  playerId: number | string,
  scope?: { guildId: number | string; contextId?: number | string },
  defaultId?: number,
) =>
  linkOptions({
    to: "/players/$playerId",
    params: { playerId: String(playerId) },
    search: {
      guild: scope && String(scope.guildId),
      context: contextParam(scope?.contextId, defaultId),
    },
  })

export const contextSearch = (search: Record<string, unknown>) =>
  omit(search, ["page", "categories", "matchAnyCategory"])
