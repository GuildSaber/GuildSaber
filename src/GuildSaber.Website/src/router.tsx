import ErrorBoundary from "@/components/ErrorBoundary"
import Layout from "@/components/Layout"
import Auth from "@/pages/Auth"
import NotFound from "@/pages/NotFound"
import PrivacyPolicy from "@/pages/PrivacyPolicy"
import HomeGuild from "@/pages/guilds/Index"
import MapsPage from "@/pages/maps/Index"
import { createBrowserRouter, Outlet, RouterProvider } from "react-router"

const router = createBrowserRouter([
  {
    path: "/",
    element: <Layout />,
    children: [
      {
        errorElement: <ErrorBoundary />,
        element: <Outlet />,
        children: [
          { index: true, element: <Auth /> },
          { path: "auth", element: <Auth /> },
          { path: "privacy-policy", element: <PrivacyPolicy /> },
          {
            path: "guilds",
            children: [
              { path: ":guildId", element: <HomeGuild /> },
              { path: ":guildId/contexts/:contextId", element: <HomeGuild /> },
              { path: ":guildId/maps/:mapId", element: <MapsPage /> },
              { path: ":guildId/contexts/:contextId/maps/:mapId", element: <MapsPage /> },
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
          {
            path: "maps/:mapId",
            element: <MapsPage />,
          },
          { path: "*", element: <NotFound /> },
        ],
      },
    ],
  },
])

const Router = () => <RouterProvider router={router} />

export default Router
