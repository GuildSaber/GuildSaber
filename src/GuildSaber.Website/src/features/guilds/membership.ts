import type { DepartGuild, Member } from "@/client"

// The two featured guilds seeded by GuildSeeder.
export const setupGuilds = [
  { id: 1, name: "Challenge Saber" },
  { id: 2, name: "BSCC" },
]

type Membership = Pick<Member, "joinState" | "permissions">

function isLeader(member: Membership) {
  return member.permissions.split(",").some((permission) => permission.trim() === "GuildLeader")
}

// Guild founders created before explicit enrollment have no join state.
export function isJoined(member?: Membership) {
  return member?.joinState === "Joined" || (member?.joinState === "None" && isLeader(member))
}

export function departureRequest(member: Membership & Pick<Member, "editedAt">): DepartGuild | undefined {
  if (isLeader(member)) {
    return
  }

  switch (member.joinState) {
    case "Requested":
      return { type: "Withdraw", expectedEditedAt: member.editedAt }

    case "Joined":
      return { type: "Leave", expectedEditedAt: member.editedAt }
  }
}
