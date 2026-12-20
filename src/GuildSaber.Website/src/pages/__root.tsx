import { createRootRoute, Outlet, useMatches } from "@tanstack/react-router"
import { Link2Off } from "lucide-react"
import { NuqsAdapter } from "nuqs/adapters/tanstack-router"
import ErrorState from "@/components/ErrorState"
import SideBar, { SidebarPortalProvider } from "@/components/SideBar"
import { cn } from "@/lib/utils"

declare module "@tanstack/react-router" {
  interface StaticDataRouteOption {
    fullWidth?: boolean
  }
}

const Layout = () => {
  const fullWidth = useMatches({
    select: (matches) => matches.some((match) => match.staticData.fullWidth),
  })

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
