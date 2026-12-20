import AccountPanel from "@/features/auth/components/AccountPanel"
import { createFileRoute } from "@tanstack/react-router"

export const Route = createFileRoute("/auth/")({ component: AccountPanel })
