import { createFileRoute } from "@tanstack/react-router"
import AccountPanel from "@/features/auth/components/AccountPanel"

export const Route = createFileRoute("/auth/")({ component: AccountPanel })
