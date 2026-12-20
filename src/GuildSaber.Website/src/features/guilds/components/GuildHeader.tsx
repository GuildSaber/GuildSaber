import { Link } from "@tanstack/react-router"
import { Medal } from "lucide-react"
import HeaderBackdrop from "@/components/HeaderBackdrop"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"
import { useSession } from "@/features/auth/hooks/useSession"
import GuildMembership from "@/features/guilds/components/GuildMembership"
import { useGuildRoute } from "@/features/guilds/hooks/useGuildRoute"
import { hasPermission, isJoined } from "@/features/guilds/utils/membership"
import { decimalToHex, getTextColor } from "@/utils/color"
import { getCdnUrl } from "@/utils/url"

const GuildHeader = () => {
  const { data: session } = useSession()
  const { guild: guildDetails, context } = useGuildRoute()

  if (!guildDetails) {
    return <LoadingSkeleton />
  }

  const { guild } = guildDetails
  const { id, info } = guild
  const guildColor = decimalToHex(info.color)
  const guildBanner = getCdnUrl(`guilds/${id}/banner.jpg`)
  const guildLogo = getCdnUrl(`guilds/${id}/logo.jpg`)

  const member = session?.members.find((candidate) => candidate.guildId === id)
  const canEditAchievements =
    session?.player.isManager ||
    (isJoined(member) && hasPermission(member, "GuildLeader", "RankingTeam"))

  return (
    <div className="isolate flex flex-col gap-4 overflow-hidden">
      <HeaderBackdrop
        src={guildLogo}
        className="h-80 mask-b-from-20% md:mask-b-from-45%"
      />
      <Image
        className="z-0 h-20 w-full rounded-xl object-cover md:h-40"
        src={guildBanner}
        alt=""
        banner
      />

      <div className="grid gap-3 md:grid-cols-[minmax(0,1fr)_auto] md:gap-6">
        <div className="flex min-w-0 flex-col items-center gap-2 md:flex-row md:items-start md:gap-4">
          <Image
            src={guildLogo}
            alt={info.name}
            className="z-10 -mt-10 size-20 rounded-lg border-4 border-background bg-card md:ml-4 md:size-34"
          />

          <div className="min-w-0 text-center md:text-left">
            <div className="flex items-center justify-center gap-2 md:justify-start">
              <h1 className="line-clamp-2 text-xl font-bold wrap-anywhere md:text-3xl">
                {info.name}
              </h1>

              {info.smallName && info.smallName !== info.name && (
                <span
                  className="shrink-0 rounded px-1.5 py-0.5 text-xs font-bold"
                  style={{
                    backgroundColor: guildColor,
                    color: getTextColor(guildColor),
                  }}
                >
                  {info.smallName}
                </span>
              )}
            </div>

            <p className="line-clamp-3 wrap-anywhere text-foreground/70">
              {info.description}
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center justify-center gap-x-3 gap-y-1 max-md:px-8 md:flex-col md:items-end md:justify-start md:max-lg:pr-9">
          <GuildMembership key={`${session?.player.id}-${id}`} guild={guild} />

          {canEditAchievements && context?.id !== undefined && (
            <Button asChild variant="outline" size="sm" className="max-lg:h-11">
              <Link
                to="/guilds/$guildId/contexts/$contextId/achievement-graph"
                params={{ guildId: String(id), contextId: String(context.id) }}
              >
                <Medal />
                Edit achievements
              </Link>
            </Button>
          )}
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
        <div className="z-10 -mt-10 size-20 shrink-0 rounded-lg bg-card md:size-34">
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
