import SideBar, { SidebarPortalProvider } from "@/components/SideBar"
import { Outlet, ScrollRestoration } from "react-router"

const Layout = () => (
  <SidebarPortalProvider>
    <div className="text-foreground flex min-h-svh w-full">
      <SideBar />

      <div className="flex min-w-0 flex-1 flex-col p-(--layout-padding) [--layout-padding:calc(var(--spacing)*3)]">
        <Outlet />
      </div>
      <ScrollRestoration />
    </div>
  </SidebarPortalProvider>
)

export default Layout
