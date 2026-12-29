import { createFileRoute } from "@tanstack/react-router"
import { Filter, SearchX } from "lucide-react"
import { isDefined, isString } from "remeda"
import ErrorState, { ResourceError } from "@/components/ErrorState"
import { SidebarPortal } from "@/components/SideBar"
import { Skeleton } from "@/components/ui/skeleton"
import ContextSelector, {
  ContextBar,
} from "@/features/guilds/components/ContextSelector"
import GuildHeader from "@/features/guilds/components/GuildHeader"
import GuildMapsFilters from "@/features/guilds/components/GuildMaps/GuildMapsFilters"
import GuildMapsList from "@/features/guilds/components/GuildMaps/GuildMapsList"
import { GuildMapsListSkeleton } from "@/features/guilds/components/GuildMaps/GuildMapsListSkeleton"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { useSelectContext } from "@/features/guilds/hooks/useSelectContext"

const GuildOverview = () => {
  const scope = useGuildRoute()
  const selectContext = useSelectContext(scope)

  const { guild, context, defaultId, isLoading, error, refetch } = scope

  if (isLoading) {
    return <GuildOverviewSkeleton />
  }

  if (!guild) {
    return <ResourceError resource="guild" error={error} retry={refetch} />
  }

  if (!context && isDefined(defaultId)) {
    return (
      <ErrorState
        icon={SearchX}
        title="Context unavailable"
        variant="warning"
        description="This context doesn't exist in this guild or you can't access it."
        showDefaultActions={false}
        actions={[
          {
            label: "Open the default context",
            onClick: () => selectContext(defaultId),
          },
        ]}
      />
    )
  }

  const contextId = context?.id
  const categories = guild.categories.filter(
    (category) => category.contextId === contextId,
  )

  return (
    <main key={guild.guild.id} className="space-y-3">
      <GuildHeader
        guild={guild.guild}
        context={context}
        defaultId={defaultId}
      />
      {isDefined(contextId) ? (
        <>
          <ContextBar>
            <ContextSelector
              contexts={guild.contexts}
              selectedId={contextId}
              onSelect={selectContext}
            />
          </ContextBar>
          <GuildMapsList guild={guild} contextId={contextId} />
          <SidebarPortal title="Filters" icon={Filter}>
            <GuildMapsFilters categories={categories} />
          </SidebarPortal>
        </>
      ) : (
        <p className="text-sm text-muted-foreground" role="status">
          No ranking contexts yet.
        </p>
      )}
    </main>
  )
}

const GuildOverviewSkeleton = () => (
  <main className="space-y-3">
    <div className="flex flex-col gap-4 overflow-hidden">
      <Skeleton className="h-20 w-full rounded-xl md:h-40" />

      <div className="grid gap-3 md:grid-cols-[minmax(0,1fr)_auto] md:gap-6">
        <div className="flex min-w-0 flex-col items-center gap-2 md:flex-row md:items-start md:gap-4">
          <div className="z-10 -mt-10 size-20 shrink-0 rounded-lg bg-card md:size-34">
            <Skeleton className="size-full rounded-lg" />
          </div>

          <div className="w-full">
            <Skeleton className="h-8 w-3/4 md:h-9" />
            <Skeleton className="mx-auto mt-2 h-4 w-2/3 md:mx-0" />
            <Skeleton className="mx-auto mt-2 h-4 w-1/2 md:mx-0" />
          </div>
        </div>

        <Skeleton className="h-11 w-28 justify-self-center md:h-9" />
      </div>
    </div>
    <div className="border-b" />
    <GuildMapsListSkeleton />
  </main>
)

export const Route = createFileRoute("/guilds/$guildId/")({
  validateSearch: ({ context }) => ({
    context: isString(context) && /^\d+$/.test(context) ? context : undefined,
  }),
  component: GuildOverview,
  pendingComponent: GuildOverviewSkeleton,
})
