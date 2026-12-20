import { LogOut } from "lucide-react"
import type { Player } from "@/client"
import Flag from "@/components/Flag"
import { Button } from "@/components/ui/button"
import { CardHeader } from "@/components/ui/card"
import { useLogout } from "@/features/auth/hooks/useLogout"

interface Props {
  player: Player
}

const AccountHeader = ({ player }: Props) => {
  const { id, playerInfo } = player
  const { mutate: logout, isPending } = useLogout(id)

  return (
    <CardHeader className="flex items-center justify-between border-b max-sm:px-4">
      <div className="flex items-center gap-3">
        <img
          src={playerInfo.avatarUrl}
          alt={playerInfo.username}
          className="size-12 shrink-0 rounded-lg object-cover"
        />

        <div>
          <div className="flex items-center gap-2">
            <Flag code={playerInfo.country} className="size-6" />
            <p className="line-clamp-1 text-xl break-all">
              {playerInfo.username}
            </p>
          </div>

          <p>
            Id:
            <span className="ml-2 inline rounded bg-gray-800 px-1 font-mono text-white/90">
              {id}
            </span>
          </p>
        </div>
      </div>

      <Button variant="ghost" onClick={() => logout()} disabled={isPending}>
        <LogOut className="h-5 w-5" />
        Logout
      </Button>
    </CardHeader>
  )
}

export default AccountHeader
