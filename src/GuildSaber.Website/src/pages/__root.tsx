import { createRootRoute, Outlet } from "@tanstack/react-router"
import { Link2Off } from "lucide-react"
import { NuqsAdapter } from "nuqs/adapters/tanstack-router"
import ErrorState from "@/components/ErrorState"
import SideBar, { SidebarPortalProvider } from "@/components/SideBar"

const Layout = () => (
  <NuqsAdapter>
    <SidebarPortalProvider>
      <div className="flex min-h-svh w-full text-foreground">
        <SideBar />

        <div className="flex min-w-0 flex-1 flex-col p-(--layout-padding) [--layout-padding:calc(var(--spacing)*3)]">
          <Outlet />
        </div>
      </div>
    </SidebarPortalProvider>
  </NuqsAdapter>
)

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
