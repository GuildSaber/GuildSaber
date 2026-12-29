import { Skeleton } from "@/components/ui/skeleton"

export const MapHeaderSkeleton = () => (
  <div className="flex flex-col gap-4">
    <div className="flex flex-col items-center gap-4 xs:flex-row xs:gap-6">
      <Skeleton className="size-28 shrink-0 rounded-lg xs:size-36 md:size-44" />

      <div className="flex min-w-0 flex-1 flex-col items-center gap-2 xs:items-start">
        <Skeleton className="h-5 w-2/3 md:h-8" />
        <Skeleton className="h-3 w-1/2 md:h-4" />

        <div className="mt-2 flex gap-1.5 md:gap-2">
          <Skeleton className="h-6 w-16 rounded md:h-7 md:w-24" />
          <Skeleton className="h-6 w-14 rounded md:h-7 md:w-20" />
          <Skeleton className="h-6 w-14 rounded md:h-7 md:w-20" />
        </div>

        <div className="mt-1 hidden max-w-full gap-2 xs:flex">
          <Skeleton className="h-7 w-20 rounded" />
          <Skeleton className="h-7 w-20 rounded" />
          <Skeleton className="h-7 w-20 rounded" />
          <Skeleton className="h-7 w-20 rounded" />
        </div>

        <div className="mt-1 hidden gap-1 xs:flex">
          <Skeleton className="h-7 w-9 rounded" />
          <Skeleton className="h-7 w-9 rounded" />
          <Skeleton className="h-7 w-9 rounded" />
          <Skeleton className="h-7 w-9 rounded" />
        </div>
      </div>
    </div>

    <div className="flex justify-center gap-2 xs:hidden">
      <Skeleton className="h-7 w-20 rounded" />
      <Skeleton className="h-7 w-20 rounded" />
      <Skeleton className="h-7 w-20 rounded" />
      <Skeleton className="h-7 w-20 rounded" />
    </div>

    <div className="flex gap-1 xs:hidden">
      <Skeleton className="h-7 flex-1 rounded" />
      <Skeleton className="h-7 flex-1 rounded" />
      <Skeleton className="h-7 flex-1 rounded" />
      <Skeleton className="h-7 flex-1 rounded" />
    </div>
  </div>
)
