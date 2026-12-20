import { ArrowUpRight, Box, CircleAlert, RefreshCw } from "lucide-react"
import { parseAsString, useQueryStates } from "nuqs"
import type {
  CubeCommunityLinkData,
  CubeCommunityLoginData,
  PlayerLinkedAccounts,
} from "@/client"
import { client } from "@/client/client.gen"
import { Button } from "@/components/ui/button"
import LinkedAccounts from "@/features/auth/components/LinkedAccounts"
import { resolveAuthCallback } from "@/features/auth/utils/authCallback"

const accountGuidance = (accounts?: PlayerLinkedAccounts) => {
  if (!accounts) {
    return "Use a Cube Community account linked to BeatLeader or ScoreSaber."
  }

  if (!accounts.steamId && !accounts.metaPCId) {
    return "To use the PC mod, link your game account on Cube Community, then refresh your links here."
  }

  return "Add accounts on Cube Community, then refresh your links here."
}

interface Props {
  accounts?: PlayerLinkedAccounts
}

const CubeCommunity = ({ accounts }: Props) => {
  const [callback] = useQueryStates({
    type: parseAsString,
    status: parseAsString,
    error: parseAsString,
    reason: parseAsString,
  })

  const { action, failure, refreshed } = resolveAuthCallback(
    callback,
    Boolean(accounts),
  )
  const refresh = action === "refresh"
  const label = refresh
    ? "Refresh linked accounts"
    : "Sign in with Cube Community"

  const returnPath = refresh ? "/auth#linked-accounts" : "/auth"
  const authUrl = client.buildUrl<
    CubeCommunityLinkData | CubeCommunityLoginData
  >({
    url: refresh ? "/auth/link/cc" : "/auth/login/cc",
    query: { returnUrl: `${window.location.origin}${returnPath}` },
  })

  return (
    <section className="grid gap-3" aria-label="Cube Community">
      {accounts && <LinkedAccounts accounts={accounts} />}

      {failure ? (
        <p role="alert" className="flex items-start gap-2 text-sm leading-5">
          <CircleAlert
            aria-hidden
            className="mt-0.5 size-4 shrink-0 text-destructive"
          />
          {failure}
        </p>
      ) : (
        <p role="status" className="text-sm text-muted-foreground">
          {refreshed ? "Linked accounts refreshed." : accountGuidance(accounts)}
        </p>
      )}

      <div className="flex flex-wrap gap-2">
        {(accounts || failure) && (
          <Button asChild variant="outline" className="h-11 grow scroll-mb-20">
            <a
              href="https://cube.community/settings/linking"
              target="_blank"
              rel="noreferrer"
            >
              Open Cube Community <ArrowUpRight aria-hidden />
            </a>
          </Button>
        )}
        <Button asChild className="h-11 grow scroll-mb-20">
          <a href={authUrl}>
            {refresh ? (
              <RefreshCw aria-hidden />
            ) : (
              <Box aria-hidden className="size-5" />
            )}
            {failure && callback.error !== "account_conflict"
              ? "Try again"
              : label}
          </a>
        </Button>
      </div>
    </section>
  )
}

export default CubeCommunity
