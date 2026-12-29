import type { DepartGuild, Member } from "@/client"

export const DepartureType = {
  Leave: "Leave",
  Withdraw: "Withdraw",
} as const satisfies { [Type in DepartGuild["type"]]: Type }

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
      return { type: DepartureType.Withdraw, expectedEditedAt: member.editedAt }

    case "Joined":
      return { type: DepartureType.Leave, expectedEditedAt: member.editedAt }
  }
}
