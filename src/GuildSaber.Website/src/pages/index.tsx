import { createFileRoute } from "@tanstack/react-router"
import AccountPanel from "@/features/auth/components/AccountPanel"
import AccountPanelSkeleton from "@/features/auth/components/AccountPanelSkeleton"

export const Route = createFileRoute("/")({
  component: AccountPanel,
  pendingComponent: AccountPanelSkeleton,
})
