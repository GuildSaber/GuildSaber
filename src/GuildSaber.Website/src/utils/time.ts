const DATE_UNITS = [
  { limit: 60, divisor: 1, short: "s", long: "second" },
  { limit: 3600, divisor: 60, short: "m", long: "minute" },
  { limit: 86400, divisor: 3600, short: "h", long: "hour" },
  { limit: 2592000, divisor: 86400, short: "d", long: "day" },
  { limit: 31104000, divisor: 2592000, short: "mo", long: "month" },
  { limit: Infinity, divisor: 31104000, short: "y", long: "year" },
] as const

export const formatDate = (
  dateStr: string,
  mode: "short" | "long" = "short",
) => {
  const diff = (Date.now() - new Date(dateStr).getTime()) / 1000

  if (diff < 60) {
    return "just now"
  }

  const unit =
    DATE_UNITS.find((u) => diff < u.limit) ?? DATE_UNITS[DATE_UNITS.length - 1]
  const value = Math.floor(diff / unit.divisor)

  if (mode === "short") {
    return `${value}${unit.short}`
  }

  return `${value} ${unit.long}${value > 1 ? "s" : ""} ago`
}

export const formatTime = (
  seconds: number,
  precision: "seconds" | "milliseconds" = "seconds",
) => {
  if (!Number.isFinite(seconds) || seconds < 0) {
    return "–"
  }

  const totalMs =
    precision === "milliseconds"
      ? Math.round(seconds * 1000)
      : Math.round(seconds) * 1000
  const hours = Math.floor(totalMs / 3_600_000)
  const minutes = Math.floor(totalMs / 60_000) % 60
  const secs = Math.floor(totalMs / 1000) % 60
  const fraction = (totalMs % 1000)
    .toString()
    .padStart(3, "0")
    .replace(/0+$/, "")
  const clock = `${minutes}:${secs.toString().padStart(2, "0")}`
  const time = hours > 0 ? `${hours}:${clock.padStart(5, "0")}` : clock

  return fraction ? `${time}.${fraction}` : time
}
