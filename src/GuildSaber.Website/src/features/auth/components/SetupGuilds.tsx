import { useQuery } from "@tanstack/react-query"
import { Link } from "@tanstack/react-router"
import { ArrowUpRight } from "lucide-react"
import type { GuildId } from "@/client"
import { getGuildOptions } from "@/client/@tanstack/react-query.gen"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"
import GuildMembership from "@/features/guilds/components/GuildMembership"
import { useGuildsStore } from "@/features/guilds/stores/guildsStore"
import { setupGuilds } from "@/features/guilds/utils/membership"
import { guildLink } from "@/features/guilds/utils/navigation"
import { getCdnUrl } from "@/utils/url"

const SetupGuilds = () => (
  <section className="@container space-y-3" aria-label="Guilds">
    <div className="flex flex-wrap items-baseline gap-x-2">
      <h2 className="text-lg font-semibold">Guilds</h2>
      <p className="text-sm text-muted-foreground">Join one or both.</p>
    </div>

    {setupGuilds.map((guild) => (
      <SetupGuild key={guild.id} {...guild} />
    ))}
  </section>
)

interface SetupGuildProps {
  id: GuildId
  name: string
}

const SetupGuild = ({ id, name }: SetupGuildProps) => {
  const setSelectedGuild = useGuildsStore((state) => state.setSelectedGuild)

  const {
    data: guild,
    isPending,
    refetch,
  } = useQuery({
    ...getGuildOptions({ path: { guildId: String(id) } }),
    placeholderData: undefined,
  })

  if (isPending) {
    return <Skeleton className="h-12" />
  }

  if (!guild) {
    return (
      <Button
        variant="outline"
        className="max-lg:h-11"
        onClick={() => void refetch()}
      >
        Retry loading {name}
      </Button>
    )
  }

  return (
    <div
      role="group"
      aria-label={guild.info.name}
      className="grid items-center gap-2 @min-[15rem]:grid-cols-[minmax(0,1fr)_auto]"
    >
      <Link
        className="group flex min-h-11 min-w-0 items-center gap-2 rounded-lg focus-visible:ring-2 @min-[20rem]:gap-3"
        {...guildLink(id)}
        onClick={() => setSelectedGuild(id)}
      >
        <Image
          className="size-10 rounded-lg object-cover @min-[20rem]:size-12"
          alt=""
          src={getCdnUrl(`guilds/${id}/logo.jpg`)}
        />

        <span className="min-w-0">
          <span className="text-sm font-semibold group-hover:underline @min-[25rem]:text-base">
            {name}
            <ArrowUpRight
              aria-hidden
              className="ml-0.5 hidden size-3.5 text-muted-foreground @min-[20rem]:inline"
            />
          </span>

          {guild.info.name !== name && (
            <span className="block text-xs wrap-anywhere text-muted-foreground">
              {guild.info.name}
            </span>
          )}
        </span>
      </Link>

      <div className="pl-12 @min-[15rem]:max-w-28 @min-[15rem]:pl-0 @min-[20rem]:max-w-36">
        <GuildMembership guild={guild} variant="profile" />
      </div>
    </div>
  )
}

export default SetupGuilds
