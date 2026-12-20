import { Skeleton } from "@/components/ui/skeleton"

export const GuildMapRowSkeleton = () => (
  <div className="grid grid-cols-[auto_minmax(0,1fr)_auto] items-center gap-x-4 gap-y-2 rounded-xl border bg-card p-3 md:grid-cols-[auto_minmax(0,1fr)_auto_auto]">
    <div className="relative size-16 md:size-18">
      <Skeleton className="size-16 rounded md:size-18" />
    </div>

    <div className="space-y-2">
      <Skeleton className="h-5 w-48 max-w-full" />
      <Skeleton className="h-4 w-32 max-w-full" />
    </div>

    <div className="flex flex-col items-end justify-end gap-1">
      <Skeleton className="h-7 w-16 rounded" />
      <Skeleton className="h-7 w-16 rounded" />
    </div>

    <div className="col-span-full grid grid-cols-4 gap-1 md:col-span-1 md:grid-cols-2">
      <Skeleton className="h-7 rounded md:w-8" />
      <Skeleton className="h-7 rounded md:w-8" />
      <Skeleton className="h-7 rounded md:w-8" />
      <Skeleton className="h-7 rounded md:w-8" />
    </div>
  </div>
)
