import { Separator } from "@/components/ui/separator"
import SetupGuilds from "@/features/auth/components/SetupGuilds"
import DiscordLinkUser from "@/features/auth/components/providers/DiscordLinkProvider"

const AuthSetupStepper = () => (
  <div className="flex flex-col gap-4 sm:gap-6">
    <SetupGuilds />
    <Separator />
    <DiscordLinkUser />
  </div>
)

export default AuthSetupStepper
