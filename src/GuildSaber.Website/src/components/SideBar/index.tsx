import MobileMenu from "@/components/SideBar/MobileMenu"
import { SidebarFooter, SidebarLink, SidebarUserLink } from "@/components/SideBar/SidebarLinks"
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
import { isJoined } from "@/features/guilds/membership"
import DesktopNotifications from "@/features/notifications/components/DesktopNotifications"
import { useNotificationSummary } from "@/features/notifications/hooks/useNotificationSummary"
import { cn } from "@/lib/utils"
import { Compass } from "lucide-react"
import { useContext } from "react"
import { Link, useLocation } from "react-router"
import { useMediaQuery } from "usehooks-ts"

export { MobileMenuSlot, SidebarPortal, SidebarPortalProvider, useCloseSidebarPortal }

const SideBar = () => {
  const { data: session } = useSession()
  const { hasContent, meta, setContainer, closeRef } = useContext(SidebarPortalContext) ?? {}
  const { pathname } = useLocation()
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
          <SidebarPortalSheet key={pathname} meta={meta} setContainer={setContainer} closeRef={closeRef} />
        )}
      </>
    )
  }

  return (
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

        <ContextSelector />

        {playerId !== undefined && (
          <DesktopNotifications key={playerId} playerId={playerId} summary={summary} onRefresh={refetch} />
        )}

        <SidebarUserLink className="mt-auto" />

        <SidebarFooter />
      </div>

      {hasContent && (
        <>
          <Separator className="h-0.5!" />

          <div ref={setContainer} className="min-h-0 flex-1 overflow-y-auto rounded-xl p-3" />
        </>
      )}
    </div>
  )
}

export default SideBar
