import { useMutation, useQueryClient } from "@tanstack/react-query"
import { isDefined } from "remeda"
import {
  createAchievement,
  createAchievementLine,
  deleteAchievement,
  deleteAchievementLine,
  updateAchievement,
  updateAchievementLine,
  updateAchievementProfileDefaultItems,
  updateAchievementProfileMainLine,
  type AchievementId,
  type AchievementLineDefinition,
  type AchievementLineId,
  type ChangeMainLine,
  type ContextId,
  type Item,
  type PlayerId,
  type SaveAchievement,
} from "@/client"
import {
  AchievementEditorError,
  requireEditorData,
  requireSuccess,
} from "@/features/achievement-editor/api"
import {
  graphQueryKey,
  type AchievementGraphConfiguration,
} from "@/features/achievement-editor/queries/graph"
import { clearExpiredSession } from "@/features/auth/queries/session"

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
          !isDefined(id)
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
          !isDefined(id)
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
