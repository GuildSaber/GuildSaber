import { Link } from "@tanstack/react-router"
import { LoaderCircle, RefreshCw } from "lucide-react"
import ErrorState from "@/components/ErrorState"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import AccountHeader from "@/features/auth/components/AccountHeader"
import AccountSetup from "@/features/auth/components/AccountSetup"
import CubeCommunity from "@/features/auth/components/CubeCommunity"
import { useSession } from "@/features/auth/hooks/useSession"

const AccountPanel = () => {
  const {
    data: session,
    isFetchedAfterMount,
    isPending,
    isError,
    refetch,
  } = useSession({ staleTime: 0 })

  if (!isFetchedAfterMount || isPending) {
    return (
      <main className="flex flex-1 items-center justify-center">
        <p role="status" className="flex items-center gap-2 text-sm">
          <LoaderCircle aria-hidden className="size-4 animate-spin" />
          Checking your session…
        </p>
      </main>
    )
  }

  if (isError) {
    return (
      <ErrorState
        title="We couldn’t check your session"
        description="Try again to load your GuildSaber account."
        actions={[
          {
            label: "Try again",
            icon: RefreshCw,
            onClick: () => void refetch(),
          },
        ]}
      />
    )
  }

  return (
    <main className="flex flex-1 flex-col items-center justify-center max-lg:pb-16">
      <Card className={session ? "w-full max-w-lg" : "w-full max-w-md"}>
        {session ? (
          <AccountHeader player={session.player} />
        ) : (
          <CardHeader className="flex items-center gap-3 max-sm:px-4">
            <img src="/gsLogo.svg" alt="" className="size-10" />
            <CardTitle className="text-lg sm:text-xl">
              Sign in to GuildSaber
            </CardTitle>
          </CardHeader>
        )}

        <CardContent className="max-sm:px-4">
          {session ? (
            <AccountSetup
              key={session.player.id}
              accounts={session.player.playerLinkedAccounts}
            />
          ) : (
            <CubeCommunity />
          )}

          <p className="mt-5 text-sm leading-5 text-muted-foreground">
            Your profile, scores and linked game and Discord IDs are public. See
            the{" "}
            <Link
              className="whitespace-nowrap text-foreground underline decoration-primary underline-offset-4"
              to="/privacy-policy"
            >
              privacy policy
            </Link>
            .
          </p>
        </CardContent>
      </Card>
    </main>
  )
}

export default AccountPanel
