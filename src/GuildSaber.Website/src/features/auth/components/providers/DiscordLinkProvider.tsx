import { Link } from "lucide-react"
import Discord from "@/components/icons/Discord"
import { Button } from "@/components/ui/button"
import { useSession } from "@/features/auth/hooks/useSession"
import { generateAuthUrl } from "@/features/auth/utils/authUrl"

const DiscordLinkProvider = () => {
  const { data: session } = useSession()
  const discordId = session?.player.playerLinkedAccounts.discordId

  const handleLink = () => {
    window.location.href = generateAuthUrl("discord", "link")
  }

  return (
    <div className="flex items-center gap-3">
      <div className="flex size-12 shrink-0 items-center justify-center rounded-lg bg-[#5865F2]">
        <Discord className="size-8 fill-white" />
      </div>

      <div className="min-w-0 flex-1">
        <h2 className="font-semibold">
          {discordId ? "Discord linked" : "Discord"}
        </h2>
        {discordId && (
          <p className="font-mono text-xs wrap-anywhere text-muted-foreground">
            {discordId}
          </p>
        )}
      </div>

      <Button variant="outline" className="max-lg:h-11" onClick={handleLink}>
        <Link aria-hidden />
        {discordId ? "Relink" : "Link"}
      </Button>
    </div>
  )
}

export default DiscordLinkProvider
