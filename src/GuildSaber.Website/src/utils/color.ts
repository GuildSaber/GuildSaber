export const decimalToHex = (argbInt?: number | string) => {
  if (!argbInt) {
    return "#000000"
  }

  const int = typeof argbInt === "string" ? parseInt(argbInt, 16) : argbInt
  const unsigned = (int & 0xffffffff) >>> 0
  const rgb = unsigned & 0x00ffffff

  return `#${rgb.toString(16).padStart(6, "0").toUpperCase()}`
}
