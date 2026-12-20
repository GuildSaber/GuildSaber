import { Link } from "@tanstack/react-router"
import { Compass, LogIn, Package } from "lucide-react"
import SidebarButton from "@/components/SideBar/SidebarButton"
import { useSession } from "@/features/auth/hooks/useSession"
import { cn } from "@/lib/utils"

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

export const SidebarUserLink = ({ onClick }: LinkProps) => {
  const { data: session } = useSession()
  const player = session?.player.playerInfo

  return (
    <SidebarButton
      asChild
      variant={player ? "ghost" : "default"}
      className={cn("max-lg:mr-11", player && "gap-1.5 py-1 pl-1.5")}
    >
      <Link to="/auth" onClick={onClick}>
        {player ? (
          <img
            alt=""
            className="size-9 shrink-0 rounded-lg object-cover"
            src={player.avatarUrl}
          />
        ) : (
          <LogIn aria-hidden className="size-6" />
        )}

        <span className="truncate">{player?.username ?? "Sign in"}</span>
      </Link>
    </SidebarButton>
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
