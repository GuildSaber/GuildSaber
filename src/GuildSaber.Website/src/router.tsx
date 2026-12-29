import { createRouter, stringifySearchWith } from "@tanstack/react-router"
import ErrorBoundary from "@/components/ErrorBoundary"
import { Skeleton } from "@/components/ui/skeleton"
import { routeTree } from "@/routeTree.gen"

export const router = createRouter({
  routeTree,
  scrollRestoration: true,
  defaultErrorComponent: ErrorBoundary,
  defaultPendingMs: 0,
  defaultPendingMinMs: 0,
  defaultPendingComponent: () => (
    <div
      role="status"
      aria-label="Loading page"
      className="mx-auto w-full max-w-3xl space-y-3 pt-6 md:pt-12"
    >
      <Skeleton className="mb-6 h-10 w-1/2" />
      <Skeleton className="h-4" />
      <Skeleton className="h-4" />
      <Skeleton className="h-4 w-2/3" />
    </div>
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
