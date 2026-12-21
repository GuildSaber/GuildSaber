import type { PlayerLinkedAccounts } from "@/client"

export const accountGuidance = (accounts?: PlayerLinkedAccounts) => {
  if (!accounts) {
    return {
      recommendBeatLeader: false,
      hint: "Use a Cube Community account linked to BeatLeader or ScoreSaber.",
    }
  }

  const recommendBeatLeader = Boolean(
    accounts.scoreSaberId && !accounts.beatLeaderId,
  )

  if (!accounts.steamId && !accounts.metaPCId) {
    return {
      recommendBeatLeader,
      hint: "To use the PC mod, link your game account on Cube Community, then refresh your links here.",
    }
  }

  return {
    recommendBeatLeader,
    hint: recommendBeatLeader
      ? "Link BeatLeader on Cube Community, then refresh your links here."
      : "Add accounts on Cube Community, then refresh your links here.",
  }
}
