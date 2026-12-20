import ErrorBoundary from "@/components/ErrorBoundary"
import { routeTree } from "@/routeTree.gen"
import { createRouter, stringifySearchWith } from "@tanstack/react-router"

export const router = createRouter({
  routeTree,
  scrollRestoration: true,
  defaultErrorComponent: ErrorBoundary,
  defaultPendingComponent: () => (
    <p role="status" className="text-muted-foreground p-6 text-sm">
      Loading…
    </p>
  ),
  // Let nuqs parse filters without converting searches like "123.0" to JSON numbers.
  parseSearch: (search) => Object.fromEntries(new URLSearchParams(search)),
  stringifySearch: stringifySearchWith(JSON.stringify),
})

declare module "@tanstack/react-router" {
  interface Register {
    router: typeof router
  }
}
