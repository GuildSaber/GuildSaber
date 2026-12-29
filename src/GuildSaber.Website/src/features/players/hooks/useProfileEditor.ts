import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import {
  resetCurrentMemberAchievementProfile,
  updateCurrentMemberAchievementProfile,
  type Item,
} from "@/client"
import {
  profileEditorKey,
  profileEditorOptions,
} from "@/features/players/queries/profileEditor"
import { playerProgressKey } from "@/features/players/queries/ranking"
import { apiErrorMessage } from "@/lib/apiError"

export function useProfileEditor(contextId: number, playerId: number) {
  const client = useQueryClient()
  const profile = useQuery(profileEditorOptions(playerId, contextId))

  const save = useMutation({
    mutationFn: async (items: Item[] | null) => {
      const options = { path: { contextId: String(contextId) }, retry: 0 }

      // An empty selection hides every pin. Only DELETE restores inheritance.
      const { error, response } =
        items === null
          ? await resetCurrentMemberAchievementProfile(options)
          : await updateCurrentMemberAchievementProfile({
              ...options,
              body: { items },
            })

      if (!response?.ok) {
        throw new Error(
          apiErrorMessage(error, "Could not save your profile. Try again."),
        )
      }
    },
    onSuccess: () =>
      Promise.all([
        client.invalidateQueries({
          queryKey: profileEditorKey(playerId, contextId),
          refetchType: "none",
        }),
        client.invalidateQueries({
          queryKey: playerProgressKey(playerId, contextId),
        }),
      ]),
  })

  return { profile, save }
}
