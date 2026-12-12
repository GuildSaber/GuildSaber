import type { GuildExtended } from "@/client"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import { Skeleton } from "@/components/ui/skeleton"
import { useSession } from "@/features/auth/hooks/useSession"
import { GuildMembership } from "@/features/guilds/components/GuildMembership"
import { useGuildContext } from "@/features/guilds/contexts/guildContext"
import { isJoined } from "@/features/guilds/membership"
import { decimalToHex, getTextColor } from "@/utils/color"
import { getCdnUrl } from "@/utils/url"
import { ChevronDown, Medal } from "lucide-react"
import { Link } from "react-router"

const AchievementEditorLink = ({ guild }: { guild: GuildExtended }) => {
  const contexts = guild.contexts.flatMap(({ id, info }) =>
    id === undefined
      ? []
      : [
          {
            id,
            name: info?.name ?? `Context #${id}`,
            path: `/guilds/${guild.guild.id}/contexts/${id}/achievement-graph`,
          },
        ],
  )

  if (!contexts.length) {
    return null
  }

  if (contexts.length === 1) {
    return (
      <Button asChild variant="outline" size="sm" className="max-lg:h-11">
        <Link to={contexts[0].path}>
          <Medal /> Edit achievements
        </Link>
      </Button>
    )
  }

  return (
    <Popover>
      <PopoverTrigger asChild>
        <Button type="button" variant="outline" size="sm" className="max-lg:h-11">
          <Medal /> Edit achievements <ChevronDown />
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="end"
        collisionPadding={12}
        aria-label="Choose a context to edit achievements"
        className="w-60 p-1"
      >
        <p className="text-muted-foreground px-3 py-2 text-xs">Choose a context</p>
        {contexts.map(({ id, name, path }) => (
          <Button asChild variant="ghost" key={id} className="w-full justify-start max-lg:h-11">
            <Link to={path}>
              <span className="truncate">{name}</span>
            </Link>
          </Button>
        ))}
      </PopoverContent>
    </Popover>
  )
}

const GuildHeader = () => {
  const { data: session } = useSession()
  const guild = useGuildContext()

  const member = session?.members.find((candidate) => candidate.guildId === guild?.guild.id)
  const canEditAchievements =
    session?.player.isManager ||
    (isJoined(member) &&
      member?.permissions.split(",").some((role) => ["GuildLeader", "RankingTeam"].includes(role.trim())))

  if (!guild) {
    return <LoadingSkeleton />
  }

  const guildColor = decimalToHex(guild.guild.info.color)
  const guildBanner = getCdnUrl(`guilds/${guild.guild.id}/banner.jpg`)

  return (
    <div className="flex flex-col gap-4 overflow-hidden">
      {guildBanner && (
        <Image className="z-0 h-20 w-full rounded-xl object-cover md:h-40" src={guildBanner} banner={true} />
      )}
      <div className="grid gap-3 md:grid-cols-[minmax(0,1fr)_auto] md:gap-6">
        <div className="flex min-w-0 flex-col items-center gap-2 md:flex-row md:items-start md:gap-4">
          <Image
            src={getCdnUrl(`guilds/${guild.guild.id}/logo.jpg`)}
            alt={guild.guild.info.name}
            className="bg-card border-background z-10 -mt-10 size-20 rounded-lg border-4 md:ml-4 md:size-34"
          />

          <div className="min-w-0 text-center md:text-left">
            <div className="flex items-center justify-center gap-2 md:justify-start">
              <h1 className="line-clamp-2 text-xl font-bold wrap-anywhere md:text-3xl">{guild.guild.info.name}</h1>
              {guild.guild.info.smallName && guild.guild.info.smallName !== guild.guild.info.name && (
                <span
                  className="shrink-0 rounded px-1.5 py-0.5 text-xs font-bold"
                  style={{ backgroundColor: guildColor, color: getTextColor(guildColor) }}
                >
                  {guild.guild.info.smallName}
                </span>
              )}
            </div>
            <p className="text-muted-foreground line-clamp-3 wrap-anywhere">{guild.guild.info.description}</p>
          </div>
        </div>

        <div className="flex flex-wrap items-center justify-center gap-x-3 gap-y-1 max-md:px-8 md:flex-col md:items-end md:justify-start md:max-lg:pr-9">
          <GuildMembership key={`${session?.player.id}-${guild.guild.id}`} guild={guild.guild} />
          {canEditAchievements && <AchievementEditorLink guild={guild} />}
        </div>
      </div>
    </div>
  )
}

const LoadingSkeleton = () => (
  <div className="flex flex-col gap-4 overflow-hidden">
    <Skeleton className="h-20 w-full rounded-xl md:h-40" />
    <div className="grid gap-3 md:grid-cols-[minmax(0,1fr)_auto] md:gap-6">
      <div className="flex min-w-0 flex-col items-center gap-2 md:flex-row md:items-start md:gap-4">
        <div className="bg-card z-10 -mt-10 size-20 shrink-0 rounded-lg md:size-34">
          <Skeleton className="size-full rounded-lg" />
        </div>
        <div className="w-full">
          <Skeleton className="h-8 w-3/4 md:h-9" />
          <Skeleton className="mx-auto mt-2 h-4 w-2/3 md:mx-0" />
          <Skeleton className="mx-auto mt-2 h-4 w-1/2 md:mx-0" />
        </div>
      </div>

      <Skeleton className="h-11 w-28 justify-self-center md:h-9" />
    </div>
  </div>
)

export default GuildHeader
