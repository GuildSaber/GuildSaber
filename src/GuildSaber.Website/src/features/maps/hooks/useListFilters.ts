import { useQueryStates, type UseQueryStatesKeysMap } from "nuqs"
import { useCallback, useEffect, useState } from "react"
import { isDefined } from "remeda"
import type { listFilterParsers } from "@/features/maps/utils/mapFilters"

type ListParsers = UseQueryStatesKeysMap & ReturnType<typeof listFilterParsers>

export const useListFilters = <T extends ListParsers>(parsers: T) => {
  const [filters, setFilters] = useQueryStates(parsers)
  const updateFilters = useCallback(
    (changes: Partial<typeof filters> | null) =>
      setFilters(changes && { page: 1, ...changes }),
    [setFilters],
  )

  return [filters, updateFilters] as const
}

export const useFilterSearch = (
  search: string,
  updateFilters: (changes: { search: string }) => Promise<URLSearchParams>,
) => {
  const [draft, setDraft] = useState<string>()

  useEffect(() => {
    if (!isDefined(draft)) {
      return
    }

    const timer = window.setTimeout(() => {
      void updateFilters({ search: draft })
      setDraft(undefined)
    }, 300)

    return () => window.clearTimeout(timer)
  }, [draft, updateFilters])

  return [draft ?? search, setDraft] as const
}
