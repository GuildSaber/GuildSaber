import {
  queryOptions,
  skipToken,
  type QueryClient,
  type QueryFunctionContext,
} from "@tanstack/react-query"
import { isDefined } from "remeda"
import {
  getAchievementConfiguration,
  getContextCategories,
  getGuildExtended,
  getPlayerExtendedAtMe,
  type Configuration,
  type ContextId,
  type GetContextCategoriesResponse,
  type GuildId,
  type PlayerId,
} from "@/client"
import { getGuildExtendedQueryKey } from "@/client/@tanstack/react-query.gen"
import {
  AchievementEditorError,
  requireEditorData,
} from "@/features/achievement-editor/api"
import {
  clearExpiredSession,
  sessionOptions,
} from "@/features/auth/queries/session"

export function editorGuildOptions(
  guildId: GuildId | undefined,
  validScope: boolean,
) {
  const path = { guildId: String(guildId ?? "") }

  return queryOptions({
    queryKey: getGuildExtendedQueryKey({ path }),
    queryFn: validScope
      ? async ({ signal }) =>
          requireEditorData(await getGuildExtended({ path, signal, retry: 0 }))
      : skipToken,
    staleTime: 0,
  })
}

export type AchievementGraphConfiguration = Configuration & {
  categories: GetContextCategoriesResponse
}

export const graphQueryKey = (
  contextId: ContextId | undefined,
  playerId: PlayerId | undefined,
  accessKey: string,
) => ["achievement-editor", contextId, playerId, accessKey] as const

async function confirmEditor(
  client: QueryClient,
  signal: AbortSignal,
  playerId: PlayerId,
) {
  const result = await getPlayerExtendedAtMe({
    signal,
    cache: "no-store",
    retry: 0,
  })

  if (result.response?.status === 401 && !signal.aborted) {
    clearExpiredSession(client, playerId)
  }

  const session = requireEditorData(result)

  if (session.player.id !== playerId) {
    if (!signal.aborted) {
      client.setQueryData(sessionOptions().queryKey, session)
    }

    throw new AchievementEditorError(403, undefined)
  }
}

async function loadGraph(
  { client, signal }: QueryFunctionContext,
  {
    contextId,
    playerId,
    confirmPlayer,
  }: {
    contextId: ContextId
    playerId: PlayerId
    confirmPlayer: boolean
  },
): Promise<AchievementGraphConfiguration> {
  const path = { contextId: String(contextId) }
  const [configuration, categories] = await Promise.all([
    getAchievementConfiguration({
      path,
      signal,
      cache: "no-store",
      retry: 0,
    }),
    getContextCategories({ path, signal, retry: 0 }),
  ])

  if (configuration.response?.status === 401 && !signal.aborted) {
    clearExpiredSession(client, playerId)
  }

  // The context categories endpoint returns 200 even for an empty list.
  if (
    configuration.response?.status === 404 &&
    categories.response?.status === 404
  ) {
    throw new AchievementEditorError(
      404,
      configuration.error,
      "This server does not provide the achievement editor. Check that the website and API versions match.",
    )
  }

  const graph = requireEditorData(configuration)
  const contextCategories = requireEditorData(categories)

  if (confirmPlayer) {
    await confirmEditor(client, signal, playerId)
  }

  return { ...graph, categories: contextCategories }
}

export function achievementGraphOptions(
  contextId: ContextId | undefined,
  playerId: PlayerId | undefined,
  access: { key: string; confirmPlayer: boolean },
) {
  return queryOptions({
    queryKey: graphQueryKey(contextId, playerId, access.key),
    queryFn:
      isDefined(contextId) && isDefined(playerId)
        ? (request) =>
            loadGraph(request, {
              contextId,
              playerId,
              confirmPlayer: access.confirmPlayer,
            })
        : skipToken,
    staleTime: 0,
    gcTime: 0,
  })
}
