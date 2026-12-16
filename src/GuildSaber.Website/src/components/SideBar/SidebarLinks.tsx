import { useSession } from "@/features/auth/hooks/useSession"
import { cn } from "@/lib/utils"
import { LogIn, Package, type LucideIcon } from "lucide-react"
import type { ReactNode } from "react"
import { Link } from "react-router"

interface SidebarLinkProps {
  to: string
  title: ReactNode
  icon?: LucideIcon
  className?: string
  newTab?: boolean
  onClick?: () => void
}

export const SidebarLink = ({ to, title, icon: Icon, className, newTab, onClick }: SidebarLinkProps) => (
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

export const SidebarUserLink = ({ className, onClick }: SidebarUserLinkProps) => {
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
        <img alt="" className="size-9 rounded-lg" src={session.player.playerInfo.avatarUrl} />
        <p className="line-clamp-1 break-all">{session.player.playerInfo.username}</p>
      </div>
    </Link>
  )
}

export const SidebarFooter = ({ onClick }: { onClick?: () => void }) => (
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
