import type { DepartGuild, Member } from "@/client"

// The two featured guilds seeded by GuildSeeder.
export const setupGuilds = [
  { id: 1, name: "Challenge Saber" },
  { id: 2, name: "BSCC" },
]

type Membership = Pick<Member, "joinState" | "permissions">

export const hasPermission = (
  member: Membership | undefined,
  ...permissions: string[]
) =>
  member?.permissions
    .split(",")
    .some((role) => permissions.includes(role.trim())) ?? false

// Guild founders created before explicit enrollment have no join state.
export const isJoined = (member?: Membership) =>
  member?.joinState === "Joined" ||
  (member?.joinState === "None" && hasPermission(member, "GuildLeader"))

export const departureRequest = (
  member: Membership & Pick<Member, "editedAt">,
): DepartGuild | undefined => {
  if (hasPermission(member, "GuildLeader")) {
    return
  }

  switch (member.joinState) {
    case "Requested":
      return { type: "Withdraw", expectedEditedAt: member.editedAt }

    case "Joined":
      return { type: "Leave", expectedEditedAt: member.editedAt }
  }
}
