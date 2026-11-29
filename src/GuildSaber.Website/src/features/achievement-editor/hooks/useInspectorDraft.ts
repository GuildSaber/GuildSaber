import type { AchievementLineDefinition, Item } from "@/client"
import type { AchievementDraft } from "@/features/achievement-editor/achievementDraft"
import { useLayoutEffect, useState } from "react"

export type AchievementSection = "details" | "prerequisites"

export interface InspectorDraft<T> {
  baseline: T
  value: T
}

export type EditorDraft =
  | { kind: "achievement"; id?: number; section: AchievementSection; state: InspectorDraft<AchievementDraft> }
  | { kind: "line"; id?: number; state: InspectorDraft<AchievementLineDefinition> }
  | { kind: "profile"; state: InspectorDraft<Item[]> }

export function useInspectorDraft<T>(
  incoming: T,
  {
    initialDraft,
    picking,
    onDraftChange,
  }: {
    initialDraft: InspectorDraft<T> | undefined
    picking: boolean
    onDraftChange: (draft: InspectorDraft<T> | null) => void
  },
) {
  const [lastIncoming, setLastIncoming] = useState(incoming)
  const [state, setState] = useState(() => initialDraft ?? { baseline: incoming, value: incoming })
  const dirty = JSON.stringify(state.value) !== JSON.stringify(state.baseline)
  const changedRemotely = dirty && JSON.stringify(incoming) !== JSON.stringify(state.baseline)

  if (!picking && !dirty && incoming !== lastIncoming) {
    setLastIncoming(incoming)
    setState({ baseline: incoming, value: incoming })
  }

  useLayoutEffect(() => {
    onDraftChange(dirty ? state : null)
  }, [dirty, state, onDraftChange])

  const setDraft = (update: (value: T) => T) => {
    setState((previous) => ({ ...previous, value: update(previous.value) }))
  }

  const resetDraft = (value = incoming) => setState({ baseline: value, value })

  return { draft: state.value, baseline: state.baseline, dirty, changedRemotely, setDraft, resetDraft }
}
