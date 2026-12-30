import "@/index.css"
import "@/lib/client"
import "@fontsource-variable/jetbrains-mono"
import "@fontsource-variable/lexend"
import { QueryClientProvider } from "@tanstack/react-query"
import { RouterProvider } from "@tanstack/react-router"
import { StrictMode } from "react"
import { createRoot } from "react-dom/client"
import { toast } from "sonner"
import { registerSW } from "virtual:pwa-register"
import { ThemeProvider } from "@/components/Theme"
import { Toaster } from "@/components/ui/sonner"
import { TooltipProvider } from "@/components/ui/tooltip"
import DialogArcViewer from "@/features/maps/components/DialogArcViewer"
import DialogReplay from "@/features/maps/components/DialogReplay"
import { listenForAppInstall } from "@/lib/pwa"
import queryClient from "@/lib/queryClient"
import { router } from "@/router"

const rootElement = document.getElementById("root")

if (import.meta.env.PROD) {
  listenForAppInstall()

  const update = registerSW({
    onNeedRefresh() {
      toast("A new version of GuildSaber is available.", {
        duration: Infinity,
        closeButton: true,
        action: { label: "Update", onClick: () => void update() },
      })
    },
  })
}

if (rootElement) {
  createRoot(rootElement).render(
    <StrictMode>
      <ThemeProvider defaultTheme="dark">
        <TooltipProvider>
          <QueryClientProvider client={queryClient}>
            <RouterProvider router={router} />
            <DialogArcViewer />
            <DialogReplay />
            <Toaster />
          </QueryClientProvider>
        </TooltipProvider>
      </ThemeProvider>
    </StrictMode>,
  )
} else {
  throw new Error("Root element not found")
}
