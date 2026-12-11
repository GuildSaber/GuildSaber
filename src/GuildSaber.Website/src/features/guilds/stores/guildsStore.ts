import { create } from "zustand"
import { createJSONStorage, persist } from "zustand/middleware"

interface GuildsStore {
  selectedGuild: number | null
  lastContexts: Record<number, number>
  setSelectedGuild: (_guildId: number | null) => void
  setLastContext: (_guildId: number, _contextId: number) => void
  clear: () => void
}

export const useGuildsStore = create<GuildsStore>()(
  persist(
    (set, get) => ({
      selectedGuild: null,
      lastContexts: {},
      setSelectedGuild: (guildId) => {
        if (guildId === get().selectedGuild) {
          return
        }

        set({ selectedGuild: guildId })
      },
      setLastContext: (guildId, contextId) => {
        set({ lastContexts: { ...get().lastContexts, [guildId]: contextId } })
      },
      clear: () => {
        set({ selectedGuild: null, lastContexts: {} })
      },
    }),
    {
      name: "guilds",
      storage: createJSONStorage(() => localStorage),
    },
  ),
)

export const selectLastContext = (guildId?: number) => (state: GuildsStore) =>
  guildId === undefined ? undefined : state.lastContexts?.[guildId]
