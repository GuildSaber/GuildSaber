import { Card, CardContent, CardHeader } from "@/components/ui/card"
import { Skeleton } from "@/components/ui/skeleton"

const AccountPanelSkeleton = () => (
  <main className="flex flex-1 flex-col items-center justify-center max-lg:pb-16">
    <Card
      role="status"
      aria-label="Checking your session"
      className="w-full max-w-md"
    >
      <CardHeader className="flex items-center gap-3 max-sm:px-4">
        <Skeleton className="size-10 rounded-lg" />
        <Skeleton className="h-5 w-1/2" />
      </CardHeader>
      <CardContent className="max-sm:px-4">
        <div className="grid h-10 content-center gap-1.5">
          <Skeleton className="h-3.5" />
          <Skeleton className="h-3.5 w-1/3" />
        </div>
        <Skeleton className="mt-3 h-11" />
        <div className="mt-5 grid h-10 content-center gap-1.5">
          <Skeleton className="h-3.5" />
          <Skeleton className="h-3.5 w-2/3" />
        </div>
      </CardContent>
    </Card>
  </main>
)

export default AccountPanelSkeleton
