import { Link } from "@tanstack/react-router"
import { Check, Clock3, LoaderCircle } from "lucide-react"
import type { Guild } from "@/client"
import { Button } from "@/components/ui/button"
import { useSession } from "@/features/auth/hooks/useSession"
import GuildApplication from "@/features/guilds/components/GuildMembership/GuildApplication"
import GuildDeparture from "@/features/guilds/components/GuildMembership/GuildDeparture"
import { useJoinGuild } from "@/features/guilds/hooks/useJoinGuild"
import {
  departureRequest,
  DepartureType,
  isJoined,
} from "@/features/guilds/utils/membership"

interface Props {
  guild: Guild
  variant?: "guild" | "profile"
}

const GuildMembership = ({ guild, variant = "guild" }: Props) => {
  const { data: session, isPending } = useSession()

  const { requireSubmission } = guild.requirements

  if (isPending) {
    return null
  }

  if (!session) {
    return (
      <Button asChild className="max-lg:h-11">
        <Link to="/auth">
          {requireSubmission ? "Sign in to apply" : "Sign in to join"}
        </Link>
      </Button>
    )
  }

  const member = session.members.find(
    (candidate) => candidate.guildId === guild.id,
  )
  const joined = isJoined(member)

  if (member && (joined || member.joinState === "Requested")) {
    const departure = departureRequest(member)
    const showJoined = joined && (variant === "guild" || !departure)

    return (
      <div className="flex flex-wrap items-center gap-x-1 @min-[15rem]:justify-end">
        {member.joinState === "Requested" && (
          <span
            className="flex items-center gap-1.5 text-sm @max-[20rem]:text-xs"
            role="status"
          >
            <Clock3
              className="size-4 shrink-0 @max-[32rem]:hidden"
              aria-hidden
            />
            <span className="@max-[32rem]:sr-only">Application pending</span>
            <span className="hidden @max-[32rem]:inline" aria-hidden>
              Pending
            </span>
          </span>
        )}

        {showJoined && (
          <span className="flex items-center gap-1.5 text-sm" role="status">
            <Check
              className="size-4 text-emerald-700 dark:text-emerald-400"
              aria-hidden
            />
            <span className={variant === "profile" ? "sr-only" : undefined}>
              Joined
            </span>
          </span>
        )}

        {/* A review in another tab must close the confirmation so a withdrawal cannot become a leave. */}
        {departure && (
          <GuildDeparture
            key={member.editedAt}
            guild={guild}
            body={departure}
            destructive={
              variant === "profile" && departure.type === DepartureType.Leave
            }
          />
        )}
      </div>
    )
  }

  if (member?.joinState === "Banned") {
    return (
      <span className="text-sm text-muted-foreground">
        Banned from this guild
      </span>
    )
  }

  if (member?.joinState === "Invited") {
    return <span className="text-sm text-muted-foreground">Invited</span>
  }

  if (requireSubmission) {
    return (
      <GuildApplication
        guild={guild}
        refused={member?.joinState === "Refused"}
      />
    )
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
