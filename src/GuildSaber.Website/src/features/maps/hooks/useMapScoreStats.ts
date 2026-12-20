import { useQuery } from "@tanstack/react-query"
import type { ScoreId } from "@/client"
import { getScoreStatisticsOptions } from "@/client/@tanstack/react-query.gen"

interface Params {
  scoreId: ScoreId
  enabled: boolean
}

export const useMapScoreStats = ({ scoreId, enabled }: Params) =>
  useQuery({
    ...getScoreStatisticsOptions({ path: { scoreId } }),
    enabled,
    placeholderData: undefined,
  })
