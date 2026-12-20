interface ContextTabLayout {
  widths: number[]
  activeIndex: number
  available: number
  gap: number
  menuWidth: number
}

export const visibleContextCount = ({
  widths,
  activeIndex,
  available,
  gap,
  menuWidth,
}: ContextTabLayout) => {
  const total = widths.reduce((sum, width) => sum + width, 0)

  if (total + gap * (widths.length - 1) <= available) {
    return widths.length
  }

  // Keep the active tab and the overflow button reachable even on a narrow phone.
  let used = widths[activeIndex] + gap + menuWidth
  let count = 1

  for (const [index, width] of widths.entries()) {
    if (index === activeIndex) {
      continue
    }

    if (used + gap + width > available) {
      break
    }

    used += gap + width
    count += 1
  }

  return count
}

export const splitContextTabs = <T>(
  contexts: T[],
  activeIndex: number,
  count: number,
) => {
  const prefix = activeIndex < count ? count : count - 1

  return {
    visible: contexts.filter(
      (_, index) => index < prefix || index === activeIndex,
    ),
    hidden: contexts.filter(
      (_, index) => index >= prefix && index !== activeIndex,
    ),
  }
}
