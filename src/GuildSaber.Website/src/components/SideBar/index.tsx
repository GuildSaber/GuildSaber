import { Link, useLocation } from "@tanstack/react-router"
import { useContext } from "react"
import { useMediaQuery } from "usehooks-ts"
import MobileMenu from "@/components/SideBar/MobileMenu"
import {
  SidebarFooter,
  SidebarJoinLink,
  SidebarModLink,
  SidebarUserLink,
} from "@/components/SideBar/SidebarLinks"
import {
  SidebarPortalContext,
  MobileMenuSlot,
  SidebarPortal,
  SidebarPortalProvider,
  useCloseSidebarPortal,
} from "@/components/SideBar/SidebarPortal"
import SidebarPortalSheet from "@/components/SideBar/SidebarPortalSheet"
import { Separator } from "@/components/ui/separator"
import { useSession } from "@/features/auth/hooks/useSession"
import ContextSelector from "@/features/guilds/components/ContextSelector"
import GuildsSelector from "@/features/guilds/components/GuildSelector"
import { isJoined } from "@/features/guilds/utils/membership"
import DesktopNotifications from "@/features/notifications/components/DesktopNotifications"
import { useNotificationSummary } from "@/features/notifications/hooks/useNotificationSummary"
import { cn } from "@/lib/utils"

export {
  MobileMenuSlot,
  SidebarPortal,
  SidebarPortalProvider,
  useCloseSidebarPortal,
}

const SideBar = () => {
  const { data: session } = useSession()
  const { hasContent, meta, setContainer, closeRef } =
    useContext(SidebarPortalContext) ?? {}
  const pathname = useLocation({ select: (location) => location.pathname })
  const isDesktop = useMediaQuery("(min-width: 64rem)")

  const playerId = session?.player.id
  const members = session?.members.filter(isJoined) ?? []
  const { data: summary, refetch } = useNotificationSummary(playerId)

  if (!isDesktop) {
    return (
      <>
        <MobileMenu
          key={playerId ?? "guest"}
          playerId={playerId}
          members={members}
          summary={summary}
          onRefresh={refetch}
        />

        {hasContent && meta && setContainer && closeRef && (
          <SidebarPortalSheet
            key={pathname}
            meta={meta}
            setContainer={setContainer}
            closeRef={closeRef}
          />
        )}
      </>
    )
  }

  return (
    <div className="sticky top-0 hidden h-svh w-84 shrink-0 flex-col gap-3 p-3 lg:flex">
      <Separator
        orientation="vertical"
        className="absolute inset-y-3 right-0 data-[orientation=vertical]:h-auto"
      />

      <div
        className={cn(
          "flex flex-col gap-4 overflow-y-auto p-3",
          hasContent ? "max-h-[55%] shrink-0" : "flex-1",
        )}
      >
        <Link to="/">
          <div className="flex items-center gap-3">
            <img src="/gsLogo.svg" alt="GuildSaber" className="h-8 w-8" />
            <h1 className="hidden text-xl font-bold text-foreground md:block">
              GuildSaber
            </h1>
          </div>
        </Link>

        <div className="flex shrink-0 flex-col gap-1 empty:hidden">
          {members.length ? (
            <GuildsSelector members={members} />
          ) : (
            playerId !== undefined && <SidebarJoinLink />
          )}

          <ContextSelector />
        </div>

        <div className="flex shrink-0 flex-col gap-1">
          <SidebarModLink />

          {playerId !== undefined && (
            <DesktopNotifications
              key={playerId}
              playerId={playerId}
              summary={summary}
              onRefresh={refetch}
            />
          )}
        </div>

        <SidebarUserLink />

        <SidebarFooter />
      </div>

      {hasContent && (
        <>
          <Separator className="h-0.5!" />

          <div
            ref={setContainer}
            className="min-h-0 flex-1 overflow-y-auto rounded-xl p-3"
          />
        </>
      )}
    </div>
  )
}

export default SideBar
