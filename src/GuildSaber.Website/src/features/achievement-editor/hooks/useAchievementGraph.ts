import {
  skipToken,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
} from "@tanstack/react-query"
import {
  createAchievement,
  createAchievementLine,
  deleteAchievement,
  deleteAchievementLine,
  getAchievementConfiguration,
  getContextCategories,
  getPlayerExtendedAtMe,
  updateAchievement,
  updateAchievementLine,
  updateAchievementProfileDefaultItems,
  updateAchievementProfileMainLine,
  type AchievementId,
  type AchievementLineDefinition,
  type AchievementLineId,
  type Configuration,
  type ChangeMainLine,
  type ContextId,
  type GetContextCategoriesResponse,
  type GetPlayerExtendedAtMeResponse,
  type Item,
  type PlayerId,
  type SaveAchievement,
} from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import {
  AchievementEditorError,
  requireEditorData,
  requireSuccess,
} from "@/features/achievement-editor/api"

function clearExpiredSession(client: QueryClient, playerId: PlayerId) {
  client.setQueryData<GetPlayerExtendedAtMeResponse | null>(
    getPlayerExtendedAtMeQueryKey(),
    (session) => (session?.player.id === playerId ? null : session),
  )
}

export type AchievementGraphConfiguration = Configuration & {
  categories: GetContextCategoriesResponse
}

const graphQueryKey = (
  contextId: ContextId | undefined,
  playerId: PlayerId | undefined,
  accessKey: string,
) => ["achievement-editor", contextId, playerId, accessKey] as const

export function useAchievementGraph(
  contextId: ContextId | undefined,
  playerId: PlayerId | undefined,
  access: { key: string; confirmPlayer: boolean },
) {
  return useQuery({
    queryKey: graphQueryKey(contextId, playerId, access.key),
    queryFn:
      contextId === undefined || playerId === undefined
        ? skipToken
        : async ({
            client,
            signal,
          }): Promise<AchievementGraphConfiguration> => {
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

            if (access.confirmPlayer) {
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
                  client.setQueryData(getPlayerExtendedAtMeQueryKey(), session)
                }

                throw new AchievementEditorError(403, undefined)
              }
            }

            return { ...graph, categories: contextCategories }
          },
    placeholderData: undefined,
    staleTime: 0,
    gcTime: 0,
  })
}

function upsertById<T extends { id: number }>(items: T[], saved: T) {
  return items.some((item) => item.id === saved.id)
    ? items.map((item) => (item.id === saved.id ? saved : item))
    : [...items, saved]
}

export function useAchievementGraphMutations(
  contextId: ContextId,
  playerId: PlayerId,
  accessKey: string,
) {
  const queryClient = useQueryClient()
  const path = { contextId: String(contextId) }
  const queryKey = graphQueryKey(contextId, playerId, accessKey)
  const refresh = () => queryClient.invalidateQueries({ queryKey, exact: true })
  const updateGraph = (
    update: (
      graph: AchievementGraphConfiguration,
    ) => AchievementGraphConfiguration,
  ) => {
    queryClient.setQueryData<AchievementGraphConfiguration>(
      queryKey,
      (graph) => graph && update(graph),
    )

    return refresh()
  }
  const refreshAfterWriteError = (error: Error) => {
    if (!(error instanceof AchievementEditorError)) {
      return
    }

    if (error.status === 401) {
      clearExpiredSession(queryClient, playerId)
    } else if (error.status === 403 || error.status === 404) {
      return refresh()
    }
  }

  return {
    saveAchievement: useMutation({
      mutationFn: async ({
        id,
        body,
      }: {
        id?: AchievementId
        body: SaveAchievement
      }) =>
        requireEditorData(
          id === undefined
            ? await createAchievement({ path, body, retry: 0 })
            : await updateAchievement({
                path: { ...path, achievementId: String(id) },
                body,
                retry: 0,
              }),
        ),
      onSuccess: (saved) =>
        updateGraph((graph) => ({
          ...graph,
          achievements: upsertById(graph.achievements, saved),
        })),
      onError: refreshAfterWriteError,
    }),
    deleteAchievement: useMutation({
      mutationFn: async (id: AchievementId) => {
        requireSuccess(
          await deleteAchievement({
            path: { ...path, achievementId: String(id) },
            retry: 0,
          }),
        )
      },
      onSuccess: (_, id) =>
        updateGraph((graph) => ({
          ...graph,
          achievements: graph.achievements.filter(
            (achievement) => achievement.id !== id,
          ),
        })),
      onError: refreshAfterWriteError,
    }),
    saveLine: useMutation({
      mutationFn: async ({
        id,
        body,
      }: {
        id?: AchievementLineId
        body: AchievementLineDefinition
      }) =>
        requireEditorData(
          id === undefined
            ? await createAchievementLine({ path, body, retry: 0 })
            : await updateAchievementLine({
                path: { ...path, lineId: String(id) },
                body,
                retry: 0,
              }),
        ),
      onSuccess: (saved) =>
        updateGraph((graph) => ({
          ...graph,
          lines: upsertById(graph.lines, saved),
        })),
      onError: refreshAfterWriteError,
    }),
    deleteLine: useMutation({
      mutationFn: async (id: AchievementLineId) => {
        requireSuccess(
          await deleteAchievementLine({
            path: { ...path, lineId: String(id) },
            retry: 0,
          }),
        )
      },
      onSuccess: (_, id) =>
        updateGraph((graph) => ({
          ...graph,
          lines: graph.lines.filter((line) => line.id !== id),
          profile:
            graph.profile.mainLineId === id
              ? { ...graph.profile, mainLineId: null }
              : graph.profile,
        })),
      onError: refreshAfterWriteError,
    }),
    saveMainLine: useMutation({
      mutationFn: async (body: ChangeMainLine) =>
        requireEditorData(
          await updateAchievementProfileMainLine({ path, body, retry: 0 }),
        ),
      onSuccess: ({ mainLineId }) =>
        updateGraph((graph) => ({
          ...graph,
          profile: { ...graph.profile, mainLineId },
        })),
      onError: (error) =>
        error instanceof AchievementEditorError && error.status === 409
          ? refresh()
          : refreshAfterWriteError(error),
    }),
    saveProfileItems: useMutation({
      mutationFn: async (items: Item[]) =>
        requireEditorData(
          await updateAchievementProfileDefaultItems({
            path,
            body: { items },
            retry: 0,
          }),
        ),
      onSuccess: ({ items }) =>
        updateGraph((graph) => ({
          ...graph,
          profile: { ...graph.profile, items },
        })),
      onError: refreshAfterWriteError,
    }),
  }
}
