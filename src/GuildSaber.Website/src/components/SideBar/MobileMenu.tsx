import { useParams } from "@tanstack/react-router"
import { useContext, useRef, useState } from "react"
import { createPortal } from "react-dom"
import type { Member, NotificationSummary, PlayerId } from "@/client"
import {
  SidebarFooter,
  SidebarJoinLink,
  SidebarModLink,
  SidebarUserLink,
} from "@/components/SideBar/SidebarLinks"
import { SidebarPortalContext } from "@/components/SideBar/SidebarPortal"
import { Button } from "@/components/ui/button"
import {
  Sheet,
  SheetContent,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet"
import ContextSelectorMobile from "@/features/guilds/components/ContextSelector/ContextSelectorMobile"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import GuildsSelectorMobile from "@/features/guilds/components/GuildSelector/GuildsSelectorMobile"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import NotificationButton from "@/features/notifications/components/NotificationButton"
import NotificationInbox from "@/features/notifications/components/NotificationInbox"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"
import {
  unreadInGuild,
  unreadLabel,
} from "@/features/notifications/utils/display"
import { cn } from "@/lib/utils"
import "./mobileMenu.css"

interface TriggerProps {
  members: Member[]
  count: number
}

const MobileMenuTrigger = ({ members, count }: TriggerProps) => {
  const slot = useContext(SidebarPortalContext)?.menuSlot
  const routeGuildId = useParams({
    strict: false,
    select: (params) => params.guildId,
  })
  const selectedGuild = useGuildsStore((state) => state.selectedGuild)

  const selected =
    members.find((guild) => guild.guildId === selectedGuild) ?? members[0]
  const activeGuildId = Number(routeGuildId) || selected?.guildId
  const activeGuild = members.find((guild) => guild.guildId === activeGuildId)

  const trigger = (
    <SheetTrigger asChild>
      <Button
        type="button"
        variant="outline"
        size="icon-lg"
        aria-label={count ? `Open menu, ${unreadLabel(count)}` : "Open menu"}
        className={cn(
          "size-11 rounded-lg bg-background p-1 hover:bg-background aria-expanded:opacity-0 motion-reduce:transition-none dark:bg-background dark:hover:bg-background",
          slot
            ? "relative"
            : "fixed right-4 bottom-[max(1.5rem,env(safe-area-inset-bottom))] z-40 md:bottom-3",
        )}
      >
        {activeGuildId ? (
          <GuildAvatar
            guildId={activeGuildId}
            name={activeGuild?.guildName}
            className="size-8.5 rounded-md"
          />
        ) : (
          <img src="/gsLogo.svg" alt="" className="size-8" />
        )}

        <UnreadBadge floating count={count} />
      </Button>
    </SheetTrigger>
  )

  return slot ? createPortal(trigger, slot) : trigger
}

type MenuView = "menu" | "notifications"

interface Props {
  playerId?: PlayerId
  members: Member[]
  summary?: NotificationSummary
  onRefresh: () => void
}

const MobileMenu = ({ playerId, members, summary, onRefresh }: Props) => {
  const [open, setOpen] = useState(false)
  const [view, setView] = useState<MenuView>("menu")
  const heading = useRef<HTMLHeadingElement>(null)
  const count = unreadInGuild(summary)

  const closeMenu = () => setOpen(false)

  const handleOpenChange = (value: boolean) => {
    setOpen(value)

    if (value) {
      setView("menu")

      if (playerId !== undefined) {
        onRefresh()
      }
    }
  }

  const changeView = (next: MenuView) => {
    setView(next)
    requestAnimationFrame(() => heading.current?.focus())
  }

  return (
    <Sheet open={open} onOpenChange={handleOpenChange}>
      <MobileMenuTrigger members={members} count={count} />

      <SheetContent
        side="bottom"
        aria-describedby={undefined}
        className={cn(
          "mobile-menu inset-x-auto right-4 bottom-[max(1.5rem,env(safe-area-inset-bottom))] md:bottom-[max(0.75rem,env(safe-area-inset-bottom))]",
          "grid grid-rows-[1fr] items-start gap-0 overflow-clip rounded-2xl rounded-br-md border outline-hidden",
          "[&>button:last-child]:top-2 [&>button:last-child]:right-2 [&>button:last-child]:col-span-full [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center",
        )}
      >
        <SheetTitle ref={heading} tabIndex={-1} className="sr-only">
          {view === "notifications" ? "Notifications" : "GuildSaber menu"}
        </SheetTitle>

        {view === "notifications" && playerId !== undefined ? (
          <NotificationInbox
            playerId={playerId}
            summary={summary}
            onClose={closeMenu}
            onBack={() => changeView("menu")}
          />
        ) : (
          <div className="flex max-h-[calc(100dvh-2.5rem)] min-h-0 flex-col">
            <div className="flex shrink-0 flex-col px-3 pt-3 pb-4">
              <SidebarUserLink onClick={closeMenu} />
            </div>

            <div className="min-h-0 overflow-y-auto overscroll-contain">
              <div className="flex flex-col gap-4 px-3 pb-3">
                <div className="flex flex-col gap-1 empty:hidden">
                  {members.length > 0 ? (
                    <GuildsSelectorMobile
                      members={members}
                      onSelect={closeMenu}
                    />
                  ) : (
                    playerId !== undefined && (
                      <SidebarJoinLink onClick={closeMenu} />
                    )
                  )}

                  <ContextSelectorMobile onSelect={closeMenu} />
                </div>

                <div className="flex flex-col gap-1">
                  <SidebarModLink onClick={closeMenu} />

                  {playerId !== undefined && (
                    <NotificationButton
                      count={count}
                      onClick={() => changeView("notifications")}
                    />
                  )}
                </div>
              </div>

              <SidebarFooter onClick={closeMenu} />
            </div>
          </div>
        )}
      </SheetContent>
    </Sheet>
  )
}

export default MobileMenu
