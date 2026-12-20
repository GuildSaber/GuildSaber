import { Separator } from "@/components/ui/separator"
import DiscordLinkProvider from "@/features/auth/components/providers/DiscordLinkProvider"
import SetupGuilds from "@/features/auth/components/SetupGuilds"

const AccountSetup = () => (
  <div className="flex flex-col gap-4 sm:gap-6">
    <SetupGuilds />
    <Separator />
    <DiscordLinkProvider />
  </div>
)

export default AccountSetup
