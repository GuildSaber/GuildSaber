import { createRootRoute, Outlet, useMatches } from "@tanstack/react-router"
import { Link2Off, WifiOff } from "lucide-react"
import { NuqsAdapter } from "nuqs/adapters/tanstack-router"
import { useState } from "react"
import { toast } from "sonner"
import { useEventListener } from "usehooks-ts"
import ErrorState from "@/components/ErrorState"
import SideBar, { SidebarPortalProvider } from "@/components/SideBar"
import { cn } from "@/lib/utils"

declare module "@tanstack/react-router" {
  interface StaticDataRouteOption {
    fullWidth?: boolean
  }
}

const Layout = () => {
  const [startedOffline, setStartedOffline] = useState(() => !navigator.onLine)

  const fullWidth = useMatches({
    select: (matches) => matches.some((match) => match.staticData.fullWidth),
  })

  useEventListener("offline", () => {
    toast("You’re offline. Reconnect to load or save changes.", {
      id: "offline",
      duration: Infinity,
    })
  })
  useEventListener("online", () => {
    toast.dismiss("offline")
    setStartedOffline(false)
  })

  if (startedOffline) {
    return (
      <main className="flex min-h-svh">
        <ErrorState
          icon={WifiOff}
          variant="info"
          title="You’re offline"
          description="GuildSaber will open this page when you reconnect."
          actions={[
            { label: "Try again", onClick: () => window.location.reload() },
          ]}
        />
      </main>
    )
  }

  return (
    <NuqsAdapter>
      <SidebarPortalProvider>
        <div className="flex min-h-svh w-full text-foreground">
          <SideBar />

          <div className="relative flex min-w-0 flex-1">
            <div
              className={cn(
                "mx-auto flex min-w-0 flex-1 flex-col p-(--layout-padding) [--layout-padding:--spacing(3)]",
                !fullWidth && "max-w-7xl sm:px-6",
              )}
            >
              <Outlet />
            </div>
          </div>
        </div>
      </SidebarPortalProvider>
    </NuqsAdapter>
  )
}

export const Route = createRootRoute({
  component: Layout,
  notFoundComponent: () => (
    <ErrorState
      icon={Link2Off}
      variant="info"
      title="Page not found"
      description="The page you're looking for doesn't exist or has been moved."
    />
  ),
})
