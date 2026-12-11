import { getGuildExtended, type PlayerId } from "@/client"
import { getGuildExtendedQueryKey } from "@/client/@tanstack/react-query.gen"
import ErrorState from "@/components/ErrorState"
import { Button } from "@/components/ui/button"
import { AchievementEditorError, requireEditorData } from "@/features/achievement-editor/api"
import { AchievementWorkbench } from "@/features/achievement-editor/components/AchievementWorkbench"
import {
  DiscardEditorChangesDialog,
  useEditorNavigationGuard,
} from "@/features/achievement-editor/components/AchievementWorkbench/DiscardEditorChangesDialog"
import { useAchievementGraph } from "@/features/achievement-editor/hooks/useAchievementGraph"
import type { EditorDraft } from "@/features/achievement-editor/hooks/useInspectorDraft"
import { useSession } from "@/features/auth/hooks/useSession"
import { skipToken, useQuery } from "@tanstack/react-query"
import { ArrowLeft, ChevronRight, LoaderCircle, LockKeyhole, RefreshCw, SearchX } from "lucide-react"
import { useCallback, useEffect, useId, useRef, useState } from "react"
import { Link, useNavigate, useParams } from "react-router"
import { contextPath, defaultContextId } from "@/features/guilds/hooks/useGuildRoute"

const positiveId = (value: string | undefined) => {
  if (!value || !/^\d+$/.test(value)) {
    return undefined
  }

  const id = Number(value)

  return id > 0 && id <= 0x7fff_ffff ? id : undefined
}

const errorStatus = (error: Error | null) => (error instanceof AchievementEditorError ? error.status : undefined)

type AccessError = 401 | 403

const AchievementGraphPage = ({ guildId, contextId }: { guildId?: number; contextId?: number }) => {
  const page = useRef<HTMLElement>(null)
  useEffect(() => {
    const viewport = window.visualViewport

    if (!viewport) {
      return
    }

    // A mobile keyboard can resize the visual viewport independently of dvh.
    const resize = () => {
      if (viewport.scale === 1) {
        page.current?.style.setProperty("--editor-height", `${viewport.height}px`)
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
  const validScope = guildId !== undefined && contextId !== undefined
  const navigate = useNavigate()
  const path = { guildId: String(guildId ?? "") }
  const guildQuery = useQuery({
    queryKey: getGuildExtendedQueryKey({ path }),
    queryFn: validScope
      ? async ({ signal }) => requireEditorData(await getGuildExtended({ path, signal, retry: 0 }))
      : skipToken,
    placeholderData: undefined,
    staleTime: 0,
  })
  const sessionQuery = useSession({ enabled: validScope, staleTime: 0 })
  const sessionReady = sessionQuery.isFetchedAfterMount
  const playerId = sessionReady ? sessionQuery.data?.player.id : undefined
  const guild = guildQuery.data?.guild.id === guildId ? guildQuery.data : undefined
  const context = guild?.contexts.find((candidate) => candidate.id === contextId)
  const guildListPath =
    guildId === undefined ? undefined : contextPath(guildId, contextId, defaultContextId(guild?.contexts))
  const viewId = useId()
  const [access, setAccess] = useState<{ version: number; error?: AccessError }>({ version: 0 })
  const accessKey = `${viewId}-${access.version}`
  const graphQuery = useAchievementGraph(context?.id, playerId, {
    key: accessKey,
    confirmPlayer: access.error !== undefined,
  })
  const graph = graphQuery.data
  const error = graphQuery.error ?? guildQuery.error ?? (context && playerId === undefined ? sessionQuery.error : null)
  const graphStatus = errorStatus(graphQuery.error)
  const status = errorStatus(error)
  const signedOut = (sessionReady && sessionQuery.data === null) || status === 401
  let denied: AccessError | undefined = undefined

  if (signedOut) {
    denied = 401
  } else if (status === 403) {
    denied = 403
  }

  const accessError = denied ?? access.error
  const [savedDraft, setSavedDraft] = useState<{ playerId: PlayerId; draft: EditorDraft } | null>(null)
  const [busy, setBusy] = useState(false)
  const hasDraft = savedDraft !== null && (playerId === undefined || savedDraft.playerId === playerId)

  if (denied !== undefined && access.error === undefined) {
    // A fresh configuration query must succeed before the draft can be reopened.
    setAccess({ version: access.version + 1, error: denied })
  } else if (denied === undefined && access.error !== undefined && graphQuery.isSuccess) {
    setAccess({ version: access.version })
  }

  if (savedDraft && !hasDraft) {
    setSavedDraft(null)
  }

  const onDraftChange = useCallback(
    (draft: EditorDraft | null) => {
      if (playerId === undefined) {
        return
      }

      if (draft) {
        setSavedDraft({ playerId, draft })
      } else {
        setSavedDraft((current) => (current?.playerId === playerId ? null : current))
      }
    },
    [playerId],
  )

  const notFound =
    !validScope ||
    errorStatus(guildQuery.error) === 404 ||
    Boolean(guild && !context && !guildQuery.isFetching && !guildQuery.error)
  const loading = !error && (!context || !sessionReady || graphQuery.isPending)
  const showWorkbench = !notFound && !accessError && !loading && graphStatus !== 404 && graph && context
  const blocker = useEditorNavigationGuard(Boolean(showWorkbench) && busy, hasDraft)

  const retry = () => {
    if (guildQuery.isError || !context) {
      void guildQuery.refetch()
    }

    if (playerId === undefined || sessionQuery.isError) {
      void sessionQuery.refetch()
    }

    if (context && playerId !== undefined) {
      void graphQuery.refetch()
    }
  }

  let content = (
    <ErrorState
      title="Could not load the achievement graph"
      description={error?.message ?? "The configuration is unavailable."}
      actions={[{ label: "Try again", icon: RefreshCw, onClick: retry, variant: "outline" }]}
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
    const draftHint = hasDraft ? " Your unsaved changes are available in this tab after you regain access." : ""
    let title = "Achievement editor access required"
    let description = "Ranking team members, guild leaders, and managers can edit this context."

    if (signedOut) {
      title = "Sign in to open the editor"
      description = "Sign in with the GuildSaber account that can edit this context."
    } else if (accessError === 401) {
      title = "Confirm access to the editor"
      description = "Try again to verify that your account can edit this context."
    }

    content = (
      <ErrorState
        icon={LockKeyhole}
        variant="warning"
        title={title}
        description={description + draftHint}
        className="[&>div:last-child]:flex-wrap [&>div:last-child]:justify-center"
        actions={
          signedOut
            ? [
                hasDraft
                  ? { label: "Sign in in a new tab", onClick: () => window.open("/auth", "_blank", "noopener") }
                  : { label: "Sign in", onClick: () => void navigate("/auth") },
                { label: "Try again", icon: RefreshCw, onClick: retry, variant: "outline" },
              ]
            : [{ label: "Try again", icon: RefreshCw, onClick: retry, variant: "outline" }]
        }
      />
    )
  } else if (loading) {
    content = (
      <div className="text-muted-foreground flex flex-1 items-center justify-center gap-2 py-20 text-sm" role="status">
        <LoaderCircle className="size-4 animate-spin" /> Loading achievement graph…
      </div>
    )
  } else if (showWorkbench && playerId !== undefined) {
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
    <main
      ref={page}
      className="achievement-editor-page mx-auto flex w-full max-w-480 min-w-0 flex-col gap-1.5 scheme-light lg:gap-4 dark:scheme-dark"
    >
      <nav
        aria-label="Achievement editor location"
        className="flex min-h-11 shrink-0 items-center gap-2 border-b text-xs sm:gap-3 lg:pb-3"
      >
        <Link to="/" className="rounded-md focus-visible:ring-2 lg:hidden" aria-label="GuildSaber home">
          <img src="/gsLogo.svg" alt="" className="size-7" />
        </Link>
        <span className="hidden font-semibold sm:inline lg:hidden">GuildSaber</span>
        <ChevronRight aria-hidden="true" className="text-muted-foreground size-3.5 shrink-0 lg:hidden" />
        {guildListPath && (
          <Link
            to={guildListPath}
            className="text-muted-foreground hover:text-foreground max-w-[42vw] truncate focus-visible:ring-2"
          >
            {guild?.guild.info.name ?? `Guild #${guildId}`}
          </Link>
        )}
        {context && (
          <>
            <ChevronRight aria-hidden="true" className="text-muted-foreground size-3.5 shrink-0" />
            <span className="text-muted-foreground truncate">{context.info?.name ?? `Context #${contextId}`}</span>
          </>
        )}
        {guildListPath && (
          <Button asChild variant="ghost" size="sm" className="ml-auto">
            <Link to={guildListPath}>
              <ArrowLeft className="size-4" />
              <span className="xs:inline hidden">Back to guild</span>
              <span className="xs:hidden sr-only">Back to guild</span>
            </Link>
          </Button>
        )}
      </nav>
      {content}
      {!showWorkbench && <DiscardEditorChangesDialog busy={false} dirty={hasDraft} blocker={blocker} />}
    </main>
  )
}

const AchievementGraph = () => {
  const params = useParams()
  const guildId = positiveId(params.guildId)
  const contextId = positiveId(params.contextId)

  return <AchievementGraphPage key={`${guildId}-${contextId}`} guildId={guildId} contextId={contextId} />
}

export default AchievementGraph
