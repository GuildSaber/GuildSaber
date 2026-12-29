export const getApiUrl = (): string => {
  const { origin, protocol, hostname } = window.location
  const apiUrl = import.meta.env.VITE_API_URL
  const loopback = ["localhost", "127.0.0.1", "[::1]"]

  if (
    import.meta.env.DEV &&
    !loopback.includes(hostname) &&
    (!apiUrl || loopback.includes(new URL(apiUrl, origin).hostname))
  ) {
    return `${origin}/api`
  }

  if (apiUrl) {
    return apiUrl
  }

  if (loopback.includes(hostname)) {
    return `${protocol}//${hostname}:5042`
  }

  if (hostname.startsWith("dev.")) {
    const domain = hostname.substring(4)

    return `${protocol}//api-dev.${domain}`
  }

  return `${protocol}//api.${hostname}`
}

export const getCdnUrl = (path: string): string => {
  const { protocol, hostname } = window.location

  if (
    import.meta.env.DEV ||
    hostname === "localhost" ||
    hostname.startsWith("dev.")
  ) {
    return `https://cdn-dev.guildsaber.com/${path}`
  }

  return `${protocol}//cdn.${hostname}/${path}`
}
