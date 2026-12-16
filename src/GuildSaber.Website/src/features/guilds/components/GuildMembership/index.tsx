import type { Guild } from "@/client"
import { Button } from "@/components/ui/button"
import { useSession } from "@/features/auth/hooks/useSession"
import GuildApplication from "@/features/guilds/components/GuildMembership/GuildApplication"
import GuildDeparture from "@/features/guilds/components/GuildMembership/GuildDeparture"
import { useJoinGuild } from "@/features/guilds/hooks/useJoinGuild"
import { isJoined } from "@/features/guilds/membership"
import { Check, Clock3, LoaderCircle } from "lucide-react"
import { Link } from "react-router"

interface Props {
  guild: Guild
}

const GuildMembership = ({ guild }: Props) => {
  const { data: session, isPending } = useSession()
  const { requireSubmission } = guild.requirements

  if (isPending) {
    return null
  }

  if (!session) {
    return (
      <Button asChild className="max-lg:h-11">
        <Link to="/auth">{requireSubmission ? "Sign in to apply" : "Sign in to join"}</Link>
      </Button>
    )
  }

  const member = session.members.find((candidate) => candidate.guildId === guild.id)

  if (member && (isJoined(member) || member.joinState === "Requested")) {
    return (
      <div className="flex flex-wrap items-center gap-x-1 @min-[15rem]:justify-end">
        <span
          className="flex items-center gap-1.5 text-sm @max-[20rem]:text-xs @max-[32rem]:[&_svg]:hidden"
          role="status"
        >
          {member.joinState === "Requested" ? (
            <>
              <Clock3 className="size-4 shrink-0" aria-hidden />
              <span className="@max-[32rem]:sr-only">Application pending</span>
              <span className="hidden @max-[32rem]:inline" aria-hidden>
                Pending
              </span>
            </>
          ) : (
            <>
              <Check className="size-4 text-emerald-700 dark:text-emerald-400" aria-hidden />
              Joined
            </>
          )}
        </span>

        {/* A review in another tab must close the confirmation so a withdrawal cannot become a leave. */}
        <GuildDeparture key={member.editedAt} member={member} guildName={guild.info.name} />
      </div>
    )
  }

  if (member?.joinState === "Banned") {
    return <span className="text-muted-foreground text-sm">Banned from this guild</span>
  }

  if (member?.joinState === "Invited") {
    return <span className="text-muted-foreground text-sm">Invited</span>
  }

  if (requireSubmission) {
    return <GuildApplication guild={guild} refused={member?.joinState === "Refused"} />
  }

  return <JoinGuildButton guild={guild} />
}

const JoinGuildButton = ({ guild }: Props) => {
  const { join, isPending } = useJoinGuild(guild)

  return (
    <Button
      aria-label={`Join ${guild.info.name}`}
      className="min-w-20 max-lg:h-11"
      disabled={isPending}
      onClick={() => join()}
    >
      {isPending && <LoaderCircle className="animate-spin" />}
      Join
    </Button>
  )
}

export default GuildMembership
