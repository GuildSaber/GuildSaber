import ErrorBoundary from "@/components/ErrorBoundary"
import Layout from "@/components/Layout"
import Auth from "@/pages/Auth"
import NotFound from "@/pages/NotFound"
import { createBrowserRouter, Outlet, RouterProvider } from "react-router"

const loadGuildPage = async () => (await import("@/pages/guilds/Index")).default
const loadMapPage = async () => (await import("@/pages/maps/Index")).default

const router = createBrowserRouter([
  {
    path: "/",
    element: <Layout />,
    children: [
      {
        errorElement: <ErrorBoundary />,
        element: <Outlet />,
        hydrateFallbackElement: (
          <p role="status" className="text-muted-foreground p-6 text-sm">
            Loading…
          </p>
        ),
        children: [
          { index: true, element: <Auth /> },
          { path: "auth", element: <Auth /> },
          {
            path: "privacy-policy",
            lazy: { Component: async () => (await import("@/pages/PrivacyPolicy")).default },
          },
          {
            path: "guilds",
            children: [
              { path: ":guildId", lazy: { Component: loadGuildPage } },
              { path: ":guildId/contexts/:contextId", lazy: { Component: loadGuildPage } },
              { path: ":guildId/maps/:mapId", lazy: { Component: loadMapPage } },
              { path: ":guildId/contexts/:contextId/maps/:mapId", lazy: { Component: loadMapPage } },
              {
                path: ":guildId/contexts/:contextId/achievement-graph",
                lazy: { Component: async () => (await import("@/pages/guilds/AchievementGraph")).default },
                hydrateFallbackElement: (
                  <p role="status" className="text-muted-foreground p-6 text-sm">
                    Loading achievement editor…
                  </p>
                ),
              },
            ],
          },
          { path: "maps/:mapId", lazy: { Component: loadMapPage } },
          { path: "*", element: <NotFound /> },
        ],
      },
    ],
  },
])

const Router = () => <RouterProvider router={router} />

export default Router
