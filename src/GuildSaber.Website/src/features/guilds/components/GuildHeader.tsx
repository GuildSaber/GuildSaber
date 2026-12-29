import { Link } from "@tanstack/react-router"
import { colord } from "colord"
import { Medal, UserRound } from "lucide-react"
import { isDefined } from "remeda"
import type { Guild, GuildContext } from "@/client"
import HeaderBackdrop from "@/components/HeaderBackdrop"
import Image from "@/components/Image"
import { Button } from "@/components/ui/button"
import { useSession } from "@/features/auth/hooks/useSession"
import GuildMembership from "@/features/guilds/components/GuildMembership"
import { hasPermission, isJoined } from "@/features/guilds/utils/membership"
import { playerLink } from "@/features/guilds/utils/navigation"
import { decimalToHex } from "@/utils/color"
import { getCdnUrl } from "@/utils/url"

const getTextColor = (background: string) => {
  const color = colord(background)
  const { h, s } = color.toHsl()

  return color.isDark() ? "#ffffff" : colord({ h, s: s * 0.5, l: 20 }).toHex()
}

interface Props {
  guild: Guild
  context?: GuildContext
  defaultId?: number
}

const GuildHeader = ({ guild, context, defaultId }: Props) => {
  const { data: session } = useSession()

  const { id, info } = guild
  const member = session?.members.find((candidate) => candidate.guildId === id)

  const guildColor = decimalToHex(info.color)
  const guildBanner = getCdnUrl(`guilds/${id}/banner.jpg`)
  const guildLogo = getCdnUrl(`guilds/${id}/logo.jpg`)

  const canEditAchievements =
    Boolean(session?.player.isManager) ||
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

          {session && isJoined(member) && isDefined(context?.id) && (
            <Button asChild variant="outline" size="sm" className="max-lg:h-11">
              <Link
                {...playerLink(
                  session.player.id,
                  { guildId: id, contextId: context.id },
                  defaultId,
                )}
              >
                <UserRound />
                My profile
              </Link>
            </Button>
          )}

          {canEditAchievements && isDefined(context?.id) && (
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

export default GuildHeader
