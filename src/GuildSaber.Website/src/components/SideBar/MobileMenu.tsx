import type { GuildId, Member, NotificationSummary, PlayerId } from "@/client"
import { SidebarFooter, SidebarJoinLink, SidebarModLink, SidebarUserLink } from "@/components/SideBar/SidebarLinks"
import { SidebarPortalContext } from "@/components/SideBar/SidebarPortal"
import { Button } from "@/components/ui/button"
import { Separator } from "@/components/ui/separator"
import { Sheet, SheetContent, SheetTitle, SheetTrigger } from "@/components/ui/sheet"
import ContextSelectorMobile from "@/features/guilds/components/ContextSelector/ContextSelectorMobile"
import { GuildAvatar } from "@/features/guilds/components/GuildAvatar"
import GuildsSelectorMobile from "@/features/guilds/components/GuildSelector/GuildsSelectorMobile"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import NotificationInbox from "@/features/notifications/components/NotificationInbox"
import NotificationPreview from "@/features/notifications/components/NotificationInbox/NotificationPreview"
import { UnreadBadge } from "@/features/notifications/components/UnreadBadge"
import { unreadInGuild, unreadLabel } from "@/features/notifications/utils"
import { cn } from "@/lib/utils"
import { useContext, useRef, useState } from "react"
import { createPortal } from "react-dom"
import { useMatch } from "react-router"

interface TriggerProps {
  members: Member[]
  count: number
}

const MobileMenuTrigger = ({ members, count }: TriggerProps) => {
  const slot = useContext(SidebarPortalContext)?.menuSlot
  const route = useMatch("/guilds/:guildId/*")
  const selectedGuild = useGuildsStore((state) => state.selectedGuild)

  const selected = members.find((guild) => guild.guildId === selectedGuild) ?? members[0]
  const activeGuildId = Number(route?.params.guildId) || selected?.guildId
  const activeGuild = members.find((guild) => guild.guildId === activeGuildId)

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

  return slot ? createPortal(trigger, slot) : trigger
}

interface Props {
  playerId?: PlayerId
  members: Member[]
  summary?: NotificationSummary
  onRefresh: () => void
}

const MobileMenu = ({ playerId, members, summary, onRefresh }: Props) => {
  const [open, setOpen] = useState(false)
  const [inbox, setInbox] = useState<{ guildId?: GuildId } | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)

  const closeMenu = () => setOpen(false)

  const handleOpenChange = (value: boolean) => {
    setOpen(value)

    if (value) {
      setInbox(null)

      if (playerId !== undefined) {
        onRefresh()
      }
    }
  }

  const viewInbox = (scope: { guildId?: GuildId } | null) => {
    setInbox(scope)
    requestAnimationFrame(() => heading.current?.focus())
  }

  return (
    <Sheet open={open} onOpenChange={handleOpenChange}>
      <MobileMenuTrigger members={members} count={unreadInGuild(summary)} />

      <SheetContent
        side="bottom"
        aria-describedby={undefined}
        className="inset-x-4 bottom-[max(1.5rem,env(safe-area-inset-bottom))] max-h-[calc(100dvh-2.5rem)] gap-0 overflow-hidden rounded-2xl rounded-br-md border outline-hidden motion-reduce:animate-none md:bottom-[max(0.75rem,env(safe-area-inset-bottom))] [&>button:last-child]:top-2 [&>button:last-child]:right-2 [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center"
      >
        <SheetTitle ref={heading} tabIndex={-1} className="sr-only">
          {inbox ? "Notifications" : "GuildSaber menu"}
        </SheetTitle>

        {inbox && playerId !== undefined ? (
          <NotificationInbox
            playerId={playerId}
            summary={summary}
            initialGuildId={inbox.guildId}
            onClose={closeMenu}
            onBack={() => viewInbox(null)}
          />
        ) : (
          <div className="min-h-0 overflow-y-auto overscroll-contain">
            <div className="flex flex-col gap-4 p-3">
              <SidebarUserLink onClick={closeMenu} />

              <div className="flex flex-col gap-1 empty:hidden">
                {members.length > 0 ? (
                  <GuildsSelectorMobile members={members} onSelect={closeMenu} />
                ) : (
                  playerId !== undefined && <SidebarJoinLink onClick={closeMenu} />
                )}

                <ContextSelectorMobile onSelect={closeMenu} />
              </div>

              <SidebarModLink onClick={closeMenu} />
            </div>

            {playerId !== undefined && (
              <>
                <Separator />

                <NotificationPreview
                  playerId={playerId}
                  summary={summary}
                  onExpand={(guildId) => viewInbox({ guildId })}
                />
              </>
            )}

            <SidebarFooter onClick={closeMenu} />
          </div>
        )}
      </SheetContent>
    </Sheet>
  )
}

export default MobileMenu
