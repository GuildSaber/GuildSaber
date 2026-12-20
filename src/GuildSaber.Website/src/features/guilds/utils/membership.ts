import type { DepartGuild, Member } from "@/client"

// The two featured guilds seeded by GuildSeeder.
export const setupGuilds = [
  { id: 1, name: "Challenge Saber" },
  { id: 2, name: "BSCC" },
]

export const hasPermission = (
  member: Pick<Member, "permissions"> | undefined,
  ...permissions: string[]
) =>
  member?.permissions
    .split(",")
    .some((role) => permissions.includes(role.trim())) ?? false

export const isJoined = (member?: Pick<Member, "joinState">) =>
  member?.joinState === "Joined"

export const departureRequest = (
  member: Pick<Member, "joinState" | "permissions" | "editedAt">,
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
