import type { ReactNode } from "react"
import ErrorState from "@/components/ErrorState"
import Pagination from "@/components/Pagination"
import { RankedScoreSkeleton } from "@/features/maps/components/RankedScoreList/RankedScoreSkeleton"

interface Props {
  isLoading: boolean
  isFetching: boolean
  isError: boolean
  totalPages?: number | string
  empty: ReactNode
  children?: ReactNode[]
}

const RankedScoreList = ({
  isLoading,
  isFetching,
  isError,
  totalPages,
  empty,
  children,
}: Props) => {
  if (isLoading) {
    return <RankedScoreSkeleton />
  }

  if (isError) {
    return (
      <ErrorState
        title="Could not load scores"
        description="Please try again in a moment."
      />
    )
  }

  return (
    <>
      {children?.length ? (
        <div className="flex flex-col gap-3 md:grid md:grid-cols-[auto_minmax(0,1fr)_auto_auto_auto_auto] md:items-start">
          {children}
        </div>
      ) : (
        empty
      )}
      <Pagination totalPages={Number(totalPages ?? 1)} isLoading={isFetching} />
    </>
  )
}

export default RankedScoreList
