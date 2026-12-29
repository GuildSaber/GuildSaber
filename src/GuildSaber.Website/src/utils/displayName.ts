export const displayName = (
  name: string | null | undefined,
  fallback: string,
) => (name?.trim() ? name : fallback)
