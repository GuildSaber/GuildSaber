interface AuthCallback {
  type: string | null
  status: string | null
  error: string | null
  reason?: string | null
}

interface AuthPrompt {
  action: "signIn" | "refresh"
  failure?: string
  refreshed?: boolean
}

export const resolveAuthCallback = (
  { type, status, error, reason }: AuthCallback,
  signedIn: boolean,
): AuthPrompt => {
  const action = signedIn ? "refresh" : "signIn"

  if (type !== "auth" && type !== "ccLink") {
    return { action }
  }

  if (status === "200" && !error) {
    return signedIn
      ? { action, refreshed: type === "ccLink" }
      : {
          action,
          failure:
            "We couldn’t confirm your session. Allow cookies for GuildSaber, then try again.",
        }
  }

  if (
    type === "ccLink" &&
    (error === "session_expired" || error === "session_changed")
  ) {
    return {
      action: "signIn",
      failure:
        "Your session expired or changed. Sign in again before updating your accounts.",
    }
  }

  return {
    action: type === "auth" ? "signIn" : action,
    failure: authFailure(type, error, reason),
  }
}

const accountConflict = (reason?: string | null) => {
  switch (reason) {
    case "game_account_in_use":
      return "One of your game accounts is already linked to another GuildSaber profile."

    case "profile_mismatch":
      return "The Cube Community account you used does not match your current GuildSaber profile."

    case "conflicting_links":
      return "Cube Community returned different IDs for the same linked service."

    case "account_changed":
      return "Your account links changed while GuildSaber was verifying them."

    default:
      return "GuildSaber couldn’t match your linked accounts to a single profile."
  }
}

const authFailure = (
  type: "auth" | "ccLink",
  error: string | null,
  conflictReason?: string | null,
) => {
  switch (error) {
    case "game_account_required": {
      const reason =
        type === "ccLink"
          ? "We couldn’t update your linked accounts."
          : "We couldn’t create your GuildSaber account."

      return `${reason} Link BeatLeader or ScoreSaber to your Cube Community account, then try again.`
    }

    case "account_conflict":
      return `${accountConflict(conflictReason)} Contact a GuildSaber manager to resolve this conflict.`

    case "registration_disabled":
      return "New GuildSaber registrations are paused. If you already have a profile, use the Cube Community account linked to it."

    case "too_many_sessions":
      return "You have too many active sessions. Sign out on another device or wait for a session to expire."

    default:
      return "We couldn’t verify your Cube Community account. Please try again."
  }
}
