import { Link } from "@tanstack/react-router"
import { CircleX } from "lucide-react"
import { parseAsString, useQueryStates } from "nuqs"
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card"
import AccountHeader from "@/features/auth/components/AccountHeader"
import AccountSetup from "@/features/auth/components/AccountSetup"
import SigninOptions from "@/features/auth/components/SigninOptions"
import { useSession } from "@/features/auth/hooks/useSession"

// The API encodes callback errors before serializing the query string.
const decodeCallbackError = (error: string) => {
  try {
    return decodeURIComponent(error.replace(/\+/g, " "))
  } catch {
    return error
  }
}

const AccountPanel = () => {
  const [{ error, type, status }] = useQueryStates({
    error: parseAsString,
    type: parseAsString,
    status: parseAsString,
  })
  const { data: session } = useSession()
  const isCallback = status && (type === "auth" || type === "discordLink")

  return (
    <main className="flex flex-1 flex-col items-center justify-center max-lg:pb-16">
      <Card className={session ? "w-full max-w-lg" : "w-full max-w-md"}>
        {session ? (
          <AccountHeader player={session.player} />
        ) : (
          <CardHeader>
            <CardTitle>Sign in</CardTitle>
            <CardDescription>Choose a method to sign in</CardDescription>
          </CardHeader>
        )}

        <CardContent className="max-sm:px-4">
          {session ? (
            <AccountSetup key={session.player.id} />
          ) : (
            <>
              <SigninOptions />

              {error && (
                <p className="mt-4 mb-2 flex items-center gap-2 break-all text-red-700">
                  <CircleX className="mr-1 inline h-5 w-5 shrink-0" />
                  {isCallback ? decodeCallbackError(error) : error}
                </p>
              )}
            </>
          )}

          <p className="mt-5 text-xs leading-5 text-muted-foreground">
            GuildSaber processes account and provider data when you sign in or
            link an account. See the{" "}
            <Link
              className="text-primary underline underline-offset-4"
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
