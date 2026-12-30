import { Link } from "@tanstack/react-router"
import { Compass, Download, LogIn, Package, Settings } from "lucide-react"
import SidebarButton from "@/components/SideBar/SidebarButton"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { useSession } from "@/features/auth/hooks/useSession"
import { playerLink } from "@/features/guilds/utils/navigation"
import { useAppInstall } from "@/lib/pwa"
import { displayName } from "@/utils/displayName"

interface LinkProps {
  onClick?: () => void
}

export const SidebarJoinLink = ({ onClick }: LinkProps) => (
  <SidebarButton asChild>
    <Link to="/auth" onClick={onClick}>
      <Compass aria-hidden className="size-6" />
      <span>Join a guild</span>
    </Link>
  </SidebarButton>
)

export const SidebarModLink = ({ onClick }: LinkProps) => (
  <SidebarButton asChild>
    <a
      href="https://github.com/GuildSaber/GuildSaber/releases/latest"
      target="_blank"
      rel="noopener noreferrer"
      onClick={onClick}
    >
      <Package aria-hidden className="size-6" />
      <span>Get PC Mod</span>
    </a>
  </SidebarButton>
)

export const SidebarInstallButton = ({ onClick }: LinkProps) => {
  const { install } = useAppInstall()

  if (!install) {
    return null
  }

  const handleInstall = () => {
    install()
    onClick?.()
  }

  return (
    <SidebarButton onClick={handleInstall}>
      <Download aria-hidden className="size-6" />
      Install GuildSaber
    </SidebarButton>
  )
}

export const SidebarUserLinks = ({ onClick }: LinkProps) => {
  const { data: session } = useSession()

  if (!session) {
    return (
      <SidebarButton asChild variant="default" className="max-lg:mr-11">
        <Link to="/auth" onClick={onClick}>
          <LogIn aria-hidden className="size-6" />
          Sign in
        </Link>
      </SidebarButton>
    )
  }

  const { id, playerInfo } = session.player

  return (
    <div className="flex shrink-0 items-center gap-1 max-lg:mr-11">
      <SidebarButton asChild className="flex-1 gap-1.5 py-1 pl-1.5">
        <Link {...playerLink(id)} onClick={onClick}>
          <img
            alt=""
            className="size-9 shrink-0 rounded-lg object-cover"
            src={playerInfo.avatarUrl}
          />
          <span className="truncate">
            {displayName(playerInfo.username, `Player #${id}`)}
          </span>
        </Link>
      </SidebarButton>

      <Tooltip>
        <TooltipTrigger asChild>
          <SidebarButton asChild className="size-11 justify-center p-0">
            <Link to="/auth" aria-label="Account settings" onClick={onClick}>
              <Settings aria-hidden className="size-5" />
            </Link>
          </SidebarButton>
        </TooltipTrigger>
        <TooltipContent>Account settings</TooltipContent>
      </Tooltip>
    </div>
  )
}

export const SidebarFooter = ({ onClick }: LinkProps) => (
  <footer className="flex flex-wrap items-center justify-start gap-x-4 text-xs text-muted-foreground max-lg:border-t max-lg:px-4 max-lg:py-1 lg:mt-auto">
    <a
      href="https://github.com/GuildSaber/GuildSaber"
      className="flex min-h-11 items-center hover:underline lg:min-h-7"
      onClick={onClick}
    >
      Source Code
    </a>

    <Link
      to="/privacy-policy"
      className="flex min-h-11 items-center hover:underline lg:min-h-7"
      onClick={onClick}
    >
      Privacy Policy
    </Link>
  </footer>
)
