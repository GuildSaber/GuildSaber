import { useQuery } from "@tanstack/react-query"
import { sessionOptions } from "@/features/auth/queries/session"

export const useSession = (
  options: { enabled?: boolean; staleTime?: number } = {},
) => useQuery({ ...sessionOptions(), ...options })
