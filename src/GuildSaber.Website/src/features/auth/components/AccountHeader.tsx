import { LogOut } from "lucide-react"
import type { Player } from "@/client"
import Flag from "@/components/Flag"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { CardHeader } from "@/components/ui/card"
import { useLogout } from "@/features/auth/hooks/useLogout"
import { displayName } from "@/utils/displayName"

interface Props {
  player: Player
}

const AccountHeader = ({ player }: Props) => {
  const { id, playerInfo } = player

  const { mutate: logout, isPending } = useLogout(id)

  return (
    <CardHeader className="flex items-center justify-between border-b max-sm:px-4">
      <div className="flex min-w-0 items-center gap-3">
        <Image
          src={playerInfo.avatarUrl}
          alt=""
          className="size-12 rounded-lg object-cover"
        />

        <div className="min-w-0">
          <div className="flex items-center gap-2">
            <Flag code={playerInfo.country} className="size-6 shrink-0" />
            <p className="truncate text-xl">
              {displayName(playerInfo.username, "Player")}
            </p>
          </div>

          <p className="text-xs text-muted-foreground">Player #{id}</p>
        </div>
      </div>

      <Button
        variant="ghost"
        className="max-lg:h-11"
        onClick={() => logout()}
        disabled={isPending}
      >
        <LogOut aria-hidden />
        Sign out
      </Button>
    </CardHeader>
  )
}

export default AccountHeader
