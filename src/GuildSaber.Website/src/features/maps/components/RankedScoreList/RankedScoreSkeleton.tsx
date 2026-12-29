import { Skeleton } from "@/components/ui/skeleton"

const RankedScoreRowSkeleton = () => (
  <div className="grid grid-cols-[2rem_repeat(2,minmax(0,1fr))] items-center gap-2 rounded-xl border bg-card p-3 md:grid-cols-[auto_minmax(0,1fr)_auto_auto_auto_auto] md:gap-x-3">
    <Skeleton className="mx-auto h-4 w-6" />

    <div className="col-span-2 flex min-h-11 min-w-0 items-center gap-2 max-md:pr-5 md:contents">
      <div className="flex min-w-0 flex-1 items-center gap-2">
        <Skeleton className="size-6 shrink-0 rounded-lg md:size-8" />
        <Skeleton className="h-3.5 w-5 shrink-0" />
        <Skeleton className="h-4 max-w-28 flex-1" />
      </div>
      <Skeleton className="h-4 w-8 shrink-0 sm:w-16" />
    </div>

    <div className="grid gap-2 max-md:row-span-2 md:pointer-fine:gap-2.5">
      <Skeleton className="size-8 rounded md:size-7.5 md:pointer-fine:h-7" />
      <Skeleton className="size-8 rounded md:size-7.5 md:pointer-fine:h-7" />
    </div>

    <div className="contents md:col-span-2 md:grid md:grid-cols-2 md:gap-2">
      <Skeleton className="h-8 md:h-7.5 md:w-20" />
      <Skeleton className="h-8 md:h-7.5 md:w-16" />
      <Skeleton className="h-8 md:h-7.5 md:w-16" />
      <Skeleton className="h-8 md:h-7.5 md:w-16" />
    </div>
  </div>
)

export const RankedScoreSkeleton = () => (
  <div className="flex flex-col gap-3">
    {Array.from({ length: 10 }).map((_, i) => (
      <RankedScoreRowSkeleton key={i} />
    ))}
  </div>
)
