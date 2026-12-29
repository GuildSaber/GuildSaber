import { useQuery } from "@tanstack/react-query"
import { createFileRoute, Link, useNavigate } from "@tanstack/react-router"
import {
  ArrowLeft,
  ChevronRight,
  Layers,
  LockKeyhole,
  RefreshCw,
  SearchX,
} from "lucide-react"
import { useCallback, useEffect, useId, useRef, useState } from "react"
import { isDefined } from "remeda"
import type { PlayerId } from "@/client"
import type { EditorDraft } from "@/features/achievement-editor/hooks/useInspectorDraft"
import ErrorState from "@/components/ErrorState"
import { MobileMenuSlot } from "@/components/SideBar"
import { Button } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"
import { AchievementEditorError } from "@/features/achievement-editor/api"
import { AchievementWorkbench } from "@/features/achievement-editor/components/AchievementWorkbench"
import {
  DiscardEditorChangesDialog,
  useEditorNavigationGuard,
} from "@/features/achievement-editor/components/AchievementWorkbench/DiscardEditorChangesDialog"
import {
  achievementGraphOptions,
  editorGuildOptions,
} from "@/features/achievement-editor/queries/graph"
import { useSession } from "@/features/auth/hooks/useSession"
import { defaultContextId, guildLink } from "@/features/guilds/utils/navigation"
import { cn } from "@/lib/utils"

const positiveId = (value: string | undefined) => {
  if (!value || !/^\d+$/.test(value)) {
    return undefined
  }

  const id = Number(value)

  return id > 0 && id <= 0x7fff_ffff ? id : undefined
}

const errorStatus = (error: Error | null) =>
  error instanceof AchievementEditorError ? error.status : undefined

type AccessError = 401 | 403

function useEditorViewport() {
  const page = useRef<HTMLElement>(null)

  useEffect(() => {
    const viewport = window.visualViewport

    if (!viewport) {
      return
    }

    // A mobile keyboard can resize the visual viewport independently of dvh.
    const resize = () => {
      if (viewport.scale === 1) {
        page.current?.style.setProperty(
          "--editor-height",
          `${viewport.height}px`,
        )
        page.current?.style.setProperty(
          "--keyboard-inset",
          `${Math.max(0, window.innerHeight - viewport.height - viewport.offsetTop)}px`,
        )
      }
    }

    resize()
    viewport.addEventListener("resize", resize)
    viewport.addEventListener("scroll", resize)

    return () => {
      viewport.removeEventListener("resize", resize)
      viewport.removeEventListener("scroll", resize)
    }
  }, [])

  return page
}

const pageLayout = cn(
  "mx-auto flex h-(--workspace-height) w-full max-w-480 min-w-0 flex-col gap-1.5 lg:gap-4",
  "lg:min-h-[calc(42rem-var(--layout-padding)*2)] lg:[--workspace-height:calc(var(--editor-height,100dvh)-var(--layout-padding)*2)]",
  "max-lg:-mb-(--layout-padding) max-lg:[--workspace-height:calc(var(--editor-height,100dvh)-var(--layout-padding))]",
  "max-lg:has-[[data-inspecting]]:h-auto max-lg:has-[[data-inspecting]]:min-h-(--workspace-height)",
  "max-lg:[--editor-nav-height:calc(3.5rem+var(--editor-nav-padding))] max-lg:[--editor-nav-padding:max(0.75rem,env(safe-area-inset-bottom))]",
  "max-lg:[--editor-actions-bottom:calc(var(--editor-nav-height)+var(--keyboard-inset,0px))]",
  "max-lg:[@media(max-height:520px)]:gap-1 max-lg:[@media(max-height:520px)]:[--editor-nav-height:calc(3rem+var(--editor-nav-padding))] max-lg:[@media(max-height:520px)]:[--editor-nav-padding:env(safe-area-inset-bottom)]",
)

const locationLayout = cn(
  "flex shrink-0 items-center gap-2 bg-background text-xs sm:gap-3 lg:min-h-11 lg:border-b lg:pb-3",
  "max-lg:sticky max-lg:bottom-[var(--keyboard-inset,0px)] max-lg:z-20 max-lg:order-last max-lg:-mx-(--layout-padding) max-lg:h-(--editor-nav-height) max-lg:border-t max-lg:px-(--layout-padding) max-lg:pb-(--editor-nav-padding)",
)

const AchievementGraphPage = ({
  guildId,
  contextId,
}: {
  guildId?: number
  contextId?: number
}) => {
  const page = useEditorViewport()
  const viewId = useId()
  const navigate = useNavigate()

  const [access, setAccess] = useState<{
    version: number
    error?: AccessError
  }>({ version: 0 })
  const [savedDraft, setSavedDraft] = useState<{
    playerId: PlayerId
    draft: EditorDraft
  } | null>(null)
  const [busy, setBusy] = useState(false)

  const validScope = isDefined(guildId) && isDefined(contextId)

  const guildQuery = useQuery(editorGuildOptions(guildId, validScope))
  const sessionQuery = useSession({ enabled: validScope, staleTime: 0 })

  const sessionReady = sessionQuery.isFetchedAfterMount
  const playerId = sessionReady ? sessionQuery.data?.player.id : undefined

  const guild =
    guildQuery.data?.guild.id === guildId ? guildQuery.data : undefined
  const context = guild?.contexts.find(
    (candidate) => candidate.id === contextId,
  )

  const accessKey = `${viewId}-${access.version}`

  const graphQuery = useQuery(
    achievementGraphOptions(context?.id, playerId, {
      key: accessKey,
      confirmPlayer: isDefined(access.error),
    }),
  )

  const graph = graphQuery.data

  const error =
    graphQuery.error ??
    guildQuery.error ??
    (context && !isDefined(playerId) ? sessionQuery.error : null)
  const graphStatus = errorStatus(graphQuery.error)
  const status = errorStatus(error)

  const signedOut =
    (sessionReady && sessionQuery.data === null) || status === 401

  let denied: AccessError | undefined = undefined

  if (signedOut) {
    denied = 401
  } else if (status === 403) {
    denied = 403
  }

  const accessError = denied ?? access.error

  const hasDraft =
    savedDraft !== null &&
    (!isDefined(playerId) || savedDraft.playerId === playerId)

  const notFound =
    !validScope ||
    errorStatus(guildQuery.error) === 404 ||
    Boolean(guild && !context && !guildQuery.isFetching && !guildQuery.error)
  const loading = !error && (!context || !sessionReady || graphQuery.isPending)

  const showWorkbench =
    !notFound &&
    !accessError &&
    !loading &&
    graphStatus !== 404 &&
    graph &&
    context

  if (isDefined(denied) && !isDefined(access.error)) {
    // A fresh configuration query must succeed before the draft can be reopened.
    setAccess({ version: access.version + 1, error: denied })
  } else if (
    !isDefined(denied) &&
    isDefined(access.error) &&
    graphQuery.isSuccess
  ) {
    setAccess({ version: access.version })
  }

  if (savedDraft && !hasDraft) {
    setSavedDraft(null)
  }

  const onDraftChange = useCallback(
    (draft: EditorDraft | null) => {
      if (!isDefined(playerId)) {
        return
      }

      if (draft) {
        setSavedDraft({ playerId, draft })
      } else {
        setSavedDraft((current) =>
          current?.playerId === playerId ? null : current,
        )
      }
    },
    [playerId],
  )

  const blocker = useEditorNavigationGuard(
    Boolean(showWorkbench) && busy,
    hasDraft,
  )

  const retry = () => {
    if (guildQuery.isError || !context) {
      void guildQuery.refetch()
    }

    if (!isDefined(playerId) || sessionQuery.isError) {
      void sessionQuery.refetch()
    }

    if (context && isDefined(playerId)) {
      void graphQuery.refetch()
    }
  }

  const guildName = guild?.guild.info.name ?? `Guild #${guildId}`
  const contextName = context?.info?.name ?? `Context #${contextId}`
  const guildListLink = !isDefined(guildId)
    ? undefined
    : guildLink(guildId, contextId, defaultContextId(guild?.contexts))

  let content = (
    <ErrorState
      title="Could not load the achievement editor"
      description={error?.message ?? "The configuration is unavailable."}
      actions={[
        {
          label: "Try again",
          icon: RefreshCw,
          onClick: retry,
          variant: "outline",
        },
      ]}
    />
  )

  if (notFound) {
    content = (
      <ErrorState
        icon={SearchX}
        variant="warning"
        title="Guild or context not found"
        description="Check that the URL names a context that belongs to this guild."
        showDefaultActions={false}
      />
    )
  } else if (context && accessError) {
    const draftHint = hasDraft
      ? " Your unsaved changes are available in this tab after you regain access."
      : ""
    let title = "Achievement editor access required"
    let description =
      "Ranking team members, guild leaders, and managers can edit this context."

    if (signedOut) {
      title = "Sign in to open the editor"
      description =
        "Sign in with the GuildSaber account that can edit this context."
    } else if (accessError === 401) {
      title = "Confirm access to the editor"
      description =
        "Try again to verify that your account can edit this context."
    }

    content = (
      <ErrorState
        icon={LockKeyhole}
        variant="warning"
        title={title}
        description={description + draftHint}
        actions={
          signedOut
            ? [
                hasDraft
                  ? {
                      label: "Sign in in a new tab",
                      onClick: () => window.open("/auth", "_blank", "noopener"),
                    }
                  : {
                      label: "Sign in",
                      onClick: () => void navigate({ to: "/auth" }),
                    },
                {
                  label: "Try again",
                  icon: RefreshCw,
                  onClick: retry,
                  variant: "outline",
                },
              ]
            : [
                {
                  label: "Try again",
                  icon: RefreshCw,
                  onClick: retry,
                  variant: "outline",
                },
              ]
        }
      />
    )
  } else if (loading) {
    content = <AchievementEditorSkeleton />
  } else if (showWorkbench && isDefined(playerId)) {
    content = (
      <AchievementWorkbench
        key={`${guildId}-${contextId}-${playerId}`}
        contextId={contextId}
        playerId={playerId}
        accessKey={accessKey}
        graph={graph}
        refreshError={error}
        draft={savedDraft?.playerId === playerId ? savedDraft.draft : null}
        blocker={blocker}
        onRetry={retry}
        onDraftChange={onDraftChange}
        onBusyChange={setBusy}
      />
    )
  }

  return (
    <main ref={page} data-stacked-actions className={pageLayout}>
      <nav aria-label="Achievement editor location" className={locationLayout}>
        {guildListLink ? (
          <Link
            {...guildListLink}
            title={guildName}
            className="flex min-w-0 items-center gap-2 rounded-md text-muted-foreground hover:text-foreground focus-visible:ring-2 max-lg:min-h-11 max-lg:max-w-[42vw]"
          >
            <ArrowLeft
              aria-hidden
              className="size-4 shrink-0 text-foreground lg:hidden"
            />
            <span className="sr-only lg:hidden">Back to guild </span>
            <span className="truncate">{guildName}</span>
          </Link>
        ) : (
          <Link
            to="/"
            className="flex min-h-11 items-center gap-2 rounded-md focus-visible:ring-2 lg:hidden"
          >
            <ArrowLeft aria-hidden className="size-4" /> GuildSaber
          </Link>
        )}
        {context && (
          <>
            <ChevronRight
              aria-hidden
              className="size-3.5 shrink-0 text-muted-foreground"
            />
            <span
              aria-current="page"
              title={contextName}
              className="flex min-w-0 items-center gap-1.5 text-muted-foreground max-lg:font-medium max-lg:text-warning"
            >
              <Layers aria-hidden className="size-4 shrink-0 lg:hidden" />
              <span className="truncate">{contextName}</span>
            </span>
          </>
        )}
        {guildListLink && (
          <Button
            asChild
            variant="ghost"
            size="sm"
            className="ml-auto max-lg:hidden"
          >
            <Link {...guildListLink}>
              <ArrowLeft className="size-4" /> Back to guild
            </Link>
          </Button>
        )}
        <MobileMenuSlot />
      </nav>
      {content}
      {!showWorkbench && (
        <DiscardEditorChangesDialog
          busy={false}
          dirty={hasDraft}
          blocker={blocker}
        />
      )}
    </main>
  )
}

const LineSkeleton = () => (
  <div className="space-y-3 px-3 py-4">
    <div className="flex items-center justify-between">
      <Skeleton className="h-4 w-32" />
      <Skeleton className="h-3 w-20" />
    </div>
    <div className="grid h-22 grid-cols-[repeat(auto-fit,minmax(7rem,1fr))] overflow-hidden">
      {Array.from({ length: 8 }, (_, index) => (
        <div key={index} className="flex h-22 flex-col items-center gap-1.5">
          <Skeleton className="size-11 rounded-full" />
          <Skeleton className="h-3 w-20" />
          <Skeleton className="h-2.5 w-12" />
        </div>
      ))}
    </div>
  </div>
)

const AchievementEditorSkeleton = () => (
  <div
    role="status"
    aria-label="Loading achievement editor"
    className="flex min-h-0 flex-1 flex-col gap-1.5 lg:gap-4"
  >
    <div className="flex shrink-0 items-center gap-2 max-lg:order-last">
      <Skeleton className="mr-auto hidden h-7 w-52 lg:block" />
      <Skeleton className="h-12 flex-1 rounded-lg lg:h-10 lg:max-w-96" />
      <Skeleton className="size-11 lg:h-8 lg:w-24" />
    </div>
    <div className="min-h-0 flex-1 divide-y overflow-hidden rounded-xl border bg-card">
      <LineSkeleton />
      <LineSkeleton />
      <LineSkeleton />
    </div>
  </div>
)

const AchievementEditorPageSkeleton = () => (
  <main className={pageLayout}>
    <div className={locationLayout}>
      <Skeleton className="h-3 w-24" />
      <Skeleton className="h-3 w-16" />
      <Skeleton className="ml-auto hidden h-8 w-28 lg:block" />
    </div>
    <AchievementEditorSkeleton />
  </main>
)

const AchievementGraph = () => {
  const params = Route.useParams()

  const guildId = positiveId(params.guildId)
  const contextId = positiveId(params.contextId)

  return (
    <AchievementGraphPage
      key={`${guildId}-${contextId}`}
      guildId={guildId}
      contextId={contextId}
    />
  )
}

export const Route = createFileRoute(
  "/guilds/$guildId/contexts/$contextId/achievement-graph",
)({
  component: AchievementGraph,
  staticData: { fullWidth: true },
  pendingComponent: AchievementEditorPageSkeleton,
})
