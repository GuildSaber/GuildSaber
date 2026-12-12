import { logout } from "@/client"
import { getPlayerExtendedAtMeQueryKey } from "@/client/@tanstack/react-query.gen"
import Flag from "@/components/Flag"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import AuthSetupStepper from "@/features/auth/components/AuthSetupStepper"
import SigninOptions from "@/features/auth/components/SigninOptions"
import { useSession } from "@/features/auth/hooks/useSession"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { notificationsKey } from "@/features/notifications/useNotifications"
import { useMutation, useQueryClient } from "@tanstack/react-query"
import { CircleX, LogOut } from "lucide-react"
import { useQueryState } from "nuqs"
import { Link } from "react-router"
import { toast } from "sonner"

const Auth = () => {
  const queryClient = useQueryClient()
  const [error] = useQueryState("error")
  const clearGuildsStore = useGuildsStore((state) => state.clear)
  const { data: session } = useSession()
  const signOut = useMutation({
    mutationFn: async () => {
      const { response } = await logout({ retry: 0 })

      if (!response?.ok && response?.status !== 401) {
        throw new Error("Could not confirm logout.")
      }
    },
    onSuccess: async () => {
      await queryClient.cancelQueries({ queryKey: getPlayerExtendedAtMeQueryKey() })
      queryClient.setQueryData(getPlayerExtendedAtMeQueryKey(), null)
      queryClient.removeQueries({ queryKey: notificationsKey(session?.player.id) })
      clearGuildsStore()
    },
    onError: () => toast.error("You may still be signed in. Try logging out again."),
  })

  return (
    <main className="flex flex-1 flex-col items-center justify-center max-lg:pb-16">
      <Card className={session ? "w-full max-w-lg" : "w-full max-w-md"}>
        {session ? (
          <CardHeader className="flex items-center justify-between border-b max-sm:px-4">
            <div className="flex items-center gap-3">
              <img
                src={session.player.playerInfo.avatarUrl}
                alt={session.player.playerInfo.username}
                className="size-12 rounded-full"
              />
              <div>
                <div className="flex items-center gap-2">
                  <Flag code={session.player.playerInfo.country} className="size-6" />
                  <p className="line-clamp-1 text-xl break-all">{session.player.playerInfo.username}</p>
                </div>

                <p>
                  Id:
                  <span className="ml-2 inline rounded bg-gray-800 px-1 font-mono text-white/90">
                    {session.player.id}
                  </span>
                </p>
              </div>
            </div>

            <Button variant="ghost" onClick={() => signOut.mutate()} disabled={signOut.isPending}>
              <LogOut className="h-5 w-5" />
              Logout
            </Button>
          </CardHeader>
        ) : (
          <CardHeader>
            <CardTitle>Sign in</CardTitle>
            <CardDescription>Choose a method to sign in</CardDescription>
          </CardHeader>
        )}
        <CardContent className="max-sm:px-4">
          {session ? (
            <AuthSetupStepper key={session.player.id} />
          ) : (
            <>
              <SigninOptions />

              {error && (
                <p className="mt-4 mb-2 flex items-center gap-2 break-all text-red-700">
                  <CircleX className="mr-1 inline h-5 w-5 shrink-0" />
                  {decodeURIComponent(error.replace(/\+/g, " "))}
                </p>
              )}
            </>
          )}
          <p className="text-muted-foreground mt-5 text-xs leading-5">
            GuildSaber processes account and provider data when you sign in or link an account. See the{" "}
            <Link className="text-primary underline underline-offset-4" to="/privacy-policy">
              privacy policy
            </Link>
            .
          </p>
        </CardContent>
      </Card>
    </main>
  )
}

export default Auth
