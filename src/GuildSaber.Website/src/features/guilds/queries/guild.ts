import { queryOptions } from "@tanstack/react-query"
import { isDefined } from "remeda"
import { getGuildExtended, type GuildId } from "@/client"
import {
  getCategoriesOptions,
  getGuildExtendedQueryKey,
} from "@/client/@tanstack/react-query.gen"
import { requireApiData } from "@/lib/apiError"

const guildPath = (guildId?: GuildId) => ({ guildId: String(guildId ?? "") })

export const guildOptions = (guildId?: GuildId) => {
  const path = guildPath(guildId)

  return queryOptions({
    queryKey: getGuildExtendedQueryKey({ path }),
    queryFn: async ({ signal }) =>
      requireApiData(await getGuildExtended({ path, signal })),
    enabled: isDefined(guildId),
  })
}

export const guildCategoriesOptions = (guildId?: GuildId) => ({
  ...getCategoriesOptions({ path: guildPath(guildId) }),
  enabled: isDefined(guildId),
})
