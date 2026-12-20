import { useLocation } from "@tanstack/react-router"
import { Trophy } from "lucide-react"
import { useEffect, useRef } from "react"
import type { PlayerLinkedAccounts } from "@/client"
import BeatLeader from "@/components/icons/Beatleader"
import Discord from "@/components/icons/Discord"

interface Props {
  accounts: PlayerLinkedAccounts
}

const LinkedAccounts = ({ accounts }: Props) => {
  const hash = useLocation({ select: (location) => location.hash })
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    if (hash === "linked-accounts") {
      heading.current?.focus({ preventScroll: true })
      heading.current?.scrollIntoView()
    }
  }, [hash])

  const providers = [
    {
      name: "BeatLeader",
      id: accounts.beatLeaderId,
      icon: <BeatLeader className="size-4" />,
    },
    {
      name: "ScoreSaber",
      id: accounts.scoreSaberId,
      icon: <Trophy className="size-4" />,
    },
    {
      name: "Discord",
      id: accounts.discordId,
      icon: <Discord className="size-4 fill-current" />,
    },
  ]

  return (
    <>
      <h2
        ref={heading}
        id="linked-accounts"
        tabIndex={-1}
        className="text-lg font-semibold"
      >
        Linked accounts
      </h2>

      <dl className="grid gap-2 text-sm">
        {providers.map(({ name, id, icon }) => (
          <div
            key={name}
            className="flex flex-wrap items-center justify-between gap-x-2 gap-y-1"
          >
            <dt className="flex items-center gap-2">
              {icon}
              {name}
            </dt>
            <dd className="text-xs wrap-anywhere text-muted-foreground">
              {id ? <span className="font-mono">{id}</span> : "Not linked"}
            </dd>
          </div>
        ))}
      </dl>
    </>
  )
}

export default LinkedAccounts
