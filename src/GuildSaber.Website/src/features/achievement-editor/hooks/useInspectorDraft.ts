import { useLayoutEffect, useState } from "react"
import { isDeepEqual } from "remeda"
import type { AchievementLineDefinition, Item } from "@/client"
import type { AchievementDraft } from "@/features/achievement-editor/utils/achievementDraft"

export type AchievementSection = "details" | "prerequisites"

export interface InspectorDraft<T> {
  baseline: T
  value: T
}

export type EditorDraft =
  | {
      kind: "achievement"
      id?: number
      section: AchievementSection
      state: InspectorDraft<AchievementDraft>
    }
  | {
      kind: "line"
      id?: number
      state: InspectorDraft<AchievementLineDefinition>
    }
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
  const [error, setError] = useState<string | null>(null)
  const [lastIncoming, setLastIncoming] = useState(incoming)
  const [state, setState] = useState(
    () => initialDraft ?? { baseline: incoming, value: incoming },
  )

  const dirty = !isDeepEqual(state.value, state.baseline)
  const changedRemotely = dirty && !isDeepEqual(incoming, state.baseline)

  if (!picking && !dirty && incoming !== lastIncoming) {
    setLastIncoming(incoming)
    setState({ baseline: incoming, value: incoming })
  }

  useLayoutEffect(() => {
    onDraftChange(dirty ? state : null)
  }, [dirty, state, onDraftChange])

  const setDraft = (update: (value: T) => T) => {
    setError(null)
    setState((previous) => ({ ...previous, value: update(previous.value) }))
  }

  const run = async (action: () => Promise<void>, fallback: string) => {
    setError(null)

    try {
      await action()
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : fallback)
    }
  }

  return {
    error,
    setError,
    run,
    draft: state.value,
    baseline: state.baseline,
    dirty,
    changedRemotely,
    setDraft,
  }
}
