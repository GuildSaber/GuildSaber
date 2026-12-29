import { isDefined, isNonNullish } from "remeda"
import type {
  AchievementDeletionConflict,
  ContextId,
  DeletionReference,
  HttpValidationProblemDetails,
} from "@/client"
import { DeletionReferenceType } from "@/features/achievement-editor/utils/achievementTypes"

export class AchievementEditorError extends Error {
  constructor(
    public readonly status: number | undefined,
    problem: unknown,
    message = getErrorMessage(status, problem),
  ) {
    super(message, { cause: problem })
    this.name = "AchievementEditorError"
  }
}

function describeReference(reference: DeletionReference) {
  switch (reference.type) {
    case DeletionReferenceType.Prerequisite:
      return `a prerequisite group in “${reference.name}”`

    case DeletionReferenceType.LineCheckpoint:
      return `a checkpoint in “${reference.name}”`

    case DeletionReferenceType.DefaultProfileItem:
      return `default profile item ${Number(reference.position) + 1}`

    default:
      return `“${reference.name}”`
  }
}

function getErrorMessage(status: number | undefined, payload: unknown) {
  if (status === 401) {
    return "Sign in to edit achievements."
  }

  if (status === 403) {
    return "Only ranking team members, guild leaders, and managers can edit achievements."
  }

  if (status === 404) {
    return "This achievement configuration or item could not be found."
  }

  if (payload && typeof payload === "object") {
    const problem = payload as HttpValidationProblemDetails &
      Partial<AchievementDeletionConflict>

    if (
      status === 409 &&
      Array.isArray(problem.dependencies) &&
      problem.dependencies.length > 0
    ) {
      const references = [
        ...new Set(problem.dependencies.map(describeReference)),
      ]

      const profileHint = problem.dependencies.some(
        (reference) =>
          reference.type === DeletionReferenceType.DefaultProfileItem,
      )
        ? " Open Profile defaults in the catalog to remove the profile item."
        : ""

      return `Referenced by ${new Intl.ListFormat("en").format(references)}. Remove these references before deleting.${profileHint}`
    }

    const messages = Object.values(problem.errors ?? {}).flat()

    if (messages.length > 0) {
      return messages.join(" ")
    }

    if (problem.detail) {
      return problem.detail
    }

    if (problem.title) {
      return problem.title
    }
  }

  return status
    ? "GuildSaber could not complete this request."
    : "Could not contact GuildSaber. Try again."
}

export function requireSuccess(result: {
  error: unknown
  response?: Response
}) {
  if (!result.response?.ok || isDefined(result.error)) {
    throw new AchievementEditorError(result.response?.status, result.error)
  }
}

export function requireEditorData<T>(result: {
  data: T | undefined
  error: unknown
  response?: Response
}): T {
  requireSuccess(result)

  if (isNonNullish(result.data)) {
    return result.data
  }

  throw new AchievementEditorError(result.response?.status, undefined)
}

export interface AchievementCoverTarget {
  contextId: ContextId
  kind: "achievement" | "line"
  id: number
}
