import type { GuildId, Member, NotificationSummary, PlayerId } from "@/client"
import { Button } from "@/components/ui/button"
import { Separator } from "@/components/ui/separator"
import { Sheet, SheetContent, SheetHeader, SheetTitle, SheetTrigger } from "@/components/ui/sheet"
import { useSession } from "@/features/auth/hooks/useSession"
import ContextSelector from "@/features/guilds/components/ContextSelector"
import ContextSelectorMobile from "@/features/guilds/components/ContextSelector/ContextSelectorMobile"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import GuildsSelector from "@/features/guilds/components/GuildSelector"
import GuildsSelectorMobile from "@/features/guilds/components/GuildSelector/GuildsSelectorMobile"
import { isJoined } from "@/features/guilds/membership"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { DesktopNotifications, NotificationInbox } from "@/features/notifications/NotificationInbox"
import { unreadInGuild, unreadLabel } from "@/features/notifications/notifications"
import { UnreadBadge } from "@/features/notifications/UnreadBadge"
import { useNotificationSummary } from "@/features/notifications/useNotifications"
import { cn } from "@/lib/utils"
import { Compass, GripVertical, LogIn, LucideIcon, Package } from "lucide-react"
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useImperativeHandle,
  useRef,
  useState,
  type ReactNode,
  type RefObject,
} from "react"
import { createPortal } from "react-dom"
import { Link, useLocation, useMatch } from "react-router"
import { useMediaQuery } from "usehooks-ts"

interface SidebarPortalMeta {
  title?: ReactNode
  icon: LucideIcon
}

type CloseSidebarPortal = (onClose?: () => void) => boolean

const SidebarPortalContext = createContext<{
  container: HTMLDivElement | null
  setContainer: (node: HTMLDivElement | null) => void
  menuSlot: HTMLDivElement | null
  setMenuSlot: (node: HTMLDivElement | null) => void
  hasContent: boolean
  meta: SidebarPortalMeta | null
  registerContent: (meta: SidebarPortalMeta) => () => void
  closeRef: RefObject<CloseSidebarPortal | null>
} | null>(null)

export const SidebarPortalProvider = ({ children }: { children: ReactNode }) => {
  const [container, setContainer] = useState<HTMLDivElement | null>(null)
  const [menuSlot, setMenuSlot] = useState<HTMLDivElement | null>(null)
  const [contentCount, setContentCount] = useState(0)
  const [meta, setMeta] = useState<SidebarPortalMeta | null>(null)
  const closeRef = useRef<CloseSidebarPortal>(null)

  const registerContent = useCallback((newMeta: SidebarPortalMeta) => {
    setContentCount((count) => count + 1)
    setMeta(newMeta)

    return () => {
      setContentCount((count) => count - 1)
      setMeta(null)
    }
  }, [])

  return (
    <SidebarPortalContext.Provider
      value={{
        container,
        setContainer,
        menuSlot,
        setMenuSlot,
        hasContent: contentCount > 0,
        meta,
        registerContent,
        closeRef,
      }}
    >
      {children}
    </SidebarPortalContext.Provider>
  )
}

/** Place the existing guild menu inside a page’s mobile navigation bar. */
export function MobileMenuSlot() {
  const sidebar = useContext(SidebarPortalContext)

  return <div ref={sidebar?.setMenuSlot} className="ml-auto size-11 shrink-0 lg:hidden" />
}

/** Close the mobile sheet when open and optionally move focus after it dismisses. */
export const useCloseSidebarPortal = () => {
  const closeRef = useContext(SidebarPortalContext)?.closeRef

  return useCallback<CloseSidebarPortal>((onClose) => closeRef?.current?.(onClose) ?? false, [closeRef])
}

const preventAutoFocus = (event: Event) => event.preventDefault()

const bindSheetViewport = (sheet: HTMLDivElement | null) => {
  const viewport = window.visualViewport

  if (!sheet || !viewport) {
    return
  }

  // A mobile keyboard can resize or shift the visual viewport independently of dvh.
  const resize = () => {
    if (viewport.scale === 1) {
      sheet.style.height = `${viewport.height}px`
      sheet.style.top = `${viewport.offsetTop}px`
    }
  }

  resize()
  viewport.addEventListener("resize", resize)
  viewport.addEventListener("scroll", resize)

  return () => {
    viewport.removeEventListener("resize", resize)
    viewport.removeEventListener("scroll", resize)
  }
}

const SidebarPortalSheet = ({
  meta,
  setContainer,
  closeRef,
}: {
  meta: SidebarPortalMeta
  setContainer: (node: HTMLDivElement | null) => void
  closeRef: RefObject<CloseSidebarPortal | null>
}) => {
  const [open, setOpen] = useState(false)
  const onCloseFocus = useRef<(() => void) | undefined>(undefined)

  useImperativeHandle(
    closeRef,
    () => (onClose) => {
      if (!open) {
        return false
      }

      onCloseFocus.current = onClose
      setOpen(false)

      return true
    },
    [open],
  )

  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        <button
          type="button"
          aria-label={typeof meta.title === "string" ? `Open ${meta.title}` : "Open panel"}
          className="bg-background/80 focus-visible:outline-ring fixed top-1/2 right-0 z-40 flex min-h-16 min-w-11 -translate-y-1/2 items-center justify-center rounded-l-lg border border-r-0 p-2 pr-3 shadow-lg focus-visible:outline-2 focus-visible:-outline-offset-2 lg:hidden"
        >
          <meta.icon aria-hidden="true" className="size-5" />
        </button>
      </SheetTrigger>
      <SheetContent
        ref={bindSheetViewport}
        aria-describedby={undefined}
        className="inset-y-auto top-0 h-dvh w-full gap-0 outline-hidden sm:max-w-md [&>button:last-child]:top-1.5 [&>button:last-child]:right-2 [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center"
        onOpenAutoFocus={preventAutoFocus}
        onCloseAutoFocus={(event) => {
          const focus = onCloseFocus.current
          onCloseFocus.current = undefined

          if (focus) {
            event.preventDefault()
            focus()
          }
        }}
      >
        <SheetHeader>
          <SheetTitle>{meta.title ?? "Panel"}</SheetTitle>
        </SheetHeader>
        <div ref={setContainer} className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 pb-4" />
      </SheetContent>
    </Sheet>
  )
}

export const SidebarPortal = ({
  children,
  title,
  icon = GripVertical,
}: { children: ReactNode } & Partial<SidebarPortalMeta>) => {
  const ctx = useContext(SidebarPortalContext)
  const registerContent = ctx?.registerContent

  useEffect(() => registerContent?.({ title, icon }), [registerContent, title, icon])

  if (!ctx?.container) {
    return null
  }

  return createPortal(children, ctx.container)
}

interface SidebarLinkProps {
  to: string
  title: ReactNode
  icon?: LucideIcon
  className?: string
  newTab?: boolean
  onClick?: () => void
}

const SidebarLink = ({ to, title, icon: Icon, className, newTab, onClick }: SidebarLinkProps) => (
  <Link
    to={to}
    target={newTab ? "_blank" : "_self"}
    rel={newTab ? "noopener noreferrer" : undefined}
    onClick={onClick}
    className={cn("flex items-center gap-3 rounded-lg px-1 py-2 hover:backdrop-brightness-120", className)}
  >
    {Icon && <Icon className="size-5" />}
    <p>{title}</p>
  </Link>
)

interface SidebarUserLinkProps {
  className?: string
  onClick?: () => void
}

const SidebarUserLink = ({ className, onClick }: SidebarUserLinkProps) => {
  const { data: session } = useSession()

  if (!session) {
    return (
      <SidebarLink
        to="/auth"
        title="Sign in"
        icon={LogIn}
        className={cn("bg-primary px-2", className)}
        onClick={onClick}
      />
    )
  }

  return (
    <Link to="/auth" className={className} onClick={onClick}>
      <div className="flex items-center gap-3 rounded-lg p-1 hover:backdrop-brightness-120">
        <img className="size-9 rounded-lg" src={session.player.playerInfo.avatarUrl} />
        <p className="line-clamp-1 break-all">{session.player.playerInfo.username}</p>
      </div>
    </Link>
  )
}

function SidebarFooter({ onClick }: { onClick?: () => void }) {
  return (
    <footer className="flex flex-wrap items-center justify-between gap-x-2 text-xs max-lg:border-t max-lg:px-4 max-lg:py-1">
      <SidebarLink
        to="https://github.com/GuildSaber/GuildSaber/releases/latest"
        title="Get PC Mod"
        icon={Package}
        className="min-h-11 gap-1.5 px-0 lg:min-h-7 lg:py-1 [&>svg]:size-4"
        newTab
        onClick={onClick}
      />
      <div className="text-muted-foreground flex items-center gap-3">
        <Link
          to="https://github.com/GuildSaber/GuildSaber"
          className="flex min-h-11 items-center hover:underline lg:min-h-7"
          onClick={onClick}
        >
          Source Code
        </Link>
        <Link to="/privacy-policy" className="flex min-h-11 items-center hover:underline lg:min-h-7" onClick={onClick}>
          Privacy Policy
        </Link>
      </div>
    </footer>
  )
}

interface MobileMenuProps {
  playerId?: PlayerId
  members: Member[]
  summary?: NotificationSummary
  onRefresh: () => void
}

function MobileMenu({ playerId, members, summary, onRefresh }: MobileMenuProps) {
  const [open, setOpen] = useState(false)
  const [inbox, setInbox] = useState<{ guildId?: GuildId } | null>(null)
  const slot = useContext(SidebarPortalContext)?.menuSlot
  const route = useMatch("/guilds/:guildId/*")
  const selectedGuild = useGuildsStore((state) => state.selectedGuild)
  const selected = members.find((guild) => guild.guildId === selectedGuild) ?? members[0]
  const activeGuildId = Number(route?.params.guildId) || selected?.guildId
  const activeGuild = members.find((guild) => guild.guildId === activeGuildId)
  const count = unreadInGuild(summary)
  const closeMenu = () => setOpen(false)
  const heading = useRef<HTMLHeadingElement>(null)

  function viewInbox(scope: { guildId?: GuildId } | null) {
    setInbox(scope)
    requestAnimationFrame(() => heading.current?.focus())
  }

  const trigger = (
    <SheetTrigger asChild>
      <Button
        type="button"
        variant="outline"
        size="icon-lg"
        aria-label={count ? `Open menu, ${unreadLabel(count)}` : "Open menu"}
        className={cn(
          "bg-background dark:bg-background size-11 rounded-lg p-1",
          slot ? "relative" : "fixed right-4 bottom-[max(1.5rem,env(safe-area-inset-bottom))] z-40 md:bottom-3",
        )}
      >
        {activeGuildId ? (
          <GuildAvatar guildId={activeGuildId} name={activeGuild?.guildName} className="size-8.5 rounded-md" />
        ) : (
          <img src="/gsLogo.svg" alt="" className="size-8" />
        )}
        <UnreadBadge floating count={count} />
      </Button>
    </SheetTrigger>
  )

  return (
    <Sheet
      open={open}
      onOpenChange={(value) => {
        if (value) {
          setInbox(null)

          if (playerId !== undefined) {
            onRefresh()
          }
        }

        setOpen(value)
      }}
    >
      {slot ? createPortal(trigger, slot) : trigger}
      <SheetContent
        side="bottom"
        aria-describedby={undefined}
        className="inset-x-4 bottom-[max(1.5rem,env(safe-area-inset-bottom))] max-h-[calc(100dvh-2.5rem)] gap-0 overflow-hidden rounded-2xl rounded-br-md border outline-hidden motion-reduce:animate-none md:bottom-[max(0.75rem,env(safe-area-inset-bottom))] [&>button:last-child]:top-2 [&>button:last-child]:right-2 [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center"
      >
        <SheetTitle ref={heading} tabIndex={-1} className="sr-only">
          {inbox ? "Notifications" : "GuildSaber menu"}
        </SheetTitle>
        <div className={cn("min-h-0 overflow-y-auto overscroll-contain", inbox && "flex flex-col")}>
          {!inbox && (
            <div className="flex flex-col gap-1 p-3">
              <SidebarUserLink className="mr-11" onClick={closeMenu} />
              {members.length > 0 ? (
                <GuildsSelectorMobile members={members} summary={summary} onSelect={closeMenu} />
              ) : (
                playerId !== undefined && (
                  <SidebarLink to="/auth" title="Join a guild" icon={Compass} onClick={closeMenu} />
                )
              )}
              <ContextSelectorMobile onSelect={closeMenu} />
            </div>
          )}
          {playerId !== undefined && (
            <>
              {!inbox && <Separator />}
              <NotificationInbox
                key={inbox ? "inbox" : "preview"}
                playerId={playerId}
                summary={summary}
                preview={!inbox}
                onRefresh={onRefresh}
                onClose={closeMenu}
                initialGuildId={inbox?.guildId}
                onExpand={(guildId) => viewInbox({ guildId })}
                onBack={() => viewInbox(null)}
              />
            </>
          )}
          {!inbox && <SidebarFooter onClick={closeMenu} />}
        </div>
      </SheetContent>
    </Sheet>
  )
}

const SideBar = () => {
  const { data: session } = useSession()
  const { hasContent, meta, setContainer, closeRef } = useContext(SidebarPortalContext) ?? {}
  const { pathname } = useLocation()
  const isDesktop = useMediaQuery("(min-width: 64rem)")
  const playerId = session?.player.id
  const members = session?.members.filter(isJoined) ?? []
  const { data: summary, refetch } = useNotificationSummary(playerId)

  return (
    <>
      <div className="sticky top-0 hidden h-svh w-84 shrink-0 flex-col gap-3 p-3 lg:flex">
        <div className={cn("flex flex-col gap-1 overflow-y-auto p-3", hasContent ? "max-h-2/5 shrink-0" : "flex-1")}>
          <Link to="/" className="mb-2">
            <div className="flex items-center gap-3">
              <img src="/gsLogo.svg" alt="GuildSaber" className="h-8 w-8" />
              <h1 className="text-foreground hidden text-xl font-bold md:block">GuildSaber</h1>
            </div>
          </Link>

          {members.length ? (
            <GuildsSelector members={members} summary={summary} />
          ) : (
            playerId !== undefined && <SidebarLink to="/auth" title="Join a guild" icon={Compass} />
          )}

          {isDesktop && <ContextSelector />}

          {isDesktop && playerId !== undefined && (
            <DesktopNotifications key={playerId} playerId={playerId} summary={summary} onRefresh={refetch} />
          )}
          <SidebarUserLink className="mt-auto" />
          <SidebarFooter />
        </div>

        {isDesktop && hasContent && (
          <>
            <Separator className="h-0.5!" />

            <div ref={setContainer} className="min-h-0 flex-1 overflow-y-auto rounded-xl p-3" />
          </>
        )}
      </div>

      {!isDesktop && (
        <MobileMenu
          key={playerId ?? "guest"}
          playerId={playerId}
          members={members}
          summary={summary}
          onRefresh={refetch}
        />
      )}

      {!isDesktop && hasContent && meta && setContainer && closeRef && (
        <SidebarPortalSheet key={pathname} meta={meta} setContainer={setContainer} closeRef={closeRef} />
      )}
    </>
  )
}

export default SideBar
