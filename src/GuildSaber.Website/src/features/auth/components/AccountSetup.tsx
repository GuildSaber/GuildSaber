import type { PlayerLinkedAccounts } from "@/client"
import { Separator } from "@/components/ui/separator"
import CubeCommunity from "@/features/auth/components/CubeCommunity"
import SetupGuilds from "@/features/auth/components/SetupGuilds"

interface Props {
  accounts: PlayerLinkedAccounts
}

const AccountSetup = ({ accounts }: Props) => (
  <div className="flex flex-col gap-4 sm:gap-6">
    <SetupGuilds />
    <Separator />
    <CubeCommunity accounts={accounts} />
  </div>
)

export default AccountSetup
