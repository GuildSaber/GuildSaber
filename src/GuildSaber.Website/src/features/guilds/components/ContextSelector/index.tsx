import { useLocation } from "@tanstack/react-router"
import { ToggleGroup } from "radix-ui"
import { useContext, useLayoutEffect, useRef, useState } from "react"
import type { GuildContext } from "@/client"
import { SidebarPortalContext } from "@/components/SideBar/SidebarPortal"
import ContextLabel from "@/features/guilds/components/ContextSelector/ContextLabel"
import ContextMenu, {
  ContextMenuLabel,
  contextMenuTriggerClass,
} from "@/features/guilds/components/ContextSelector/ContextMenu"
import {
  splitContextTabs,
  visibleContextCount,
} from "@/features/guilds/utils/contextTabs"
import { cn } from "@/lib/utils"

interface Props {
  contexts: GuildContext[]
  selectedId: number
  onSelect: (id: number) => void
}

const ContextSelector = ({ contexts, selectedId, onSelect }: Props) => {
  const hasSidePanel = useContext(SidebarPortalContext)?.hasContent
  const available = contexts.filter((context) => context.id !== undefined)

  if (
    available.length < 2 ||
    !available.some((context) => context.id === selectedId)
  ) {
    return null
  }

  return (
    <div
      className={cn(
        "flex min-h-11 items-center border-b",
        // Leave room for the floating Filters or Achievements button while scrolling.
        hasSidePanel && "max-lg:pr-10",
      )}
    >
      <ContextTabs
        contexts={available}
        selectedId={selectedId}
        onSelect={onSelect}
      />
    </div>
  )
}

const tabClass =
  "inline-flex h-11 min-w-0 items-center justify-center rounded-t-lg border-b-2 border-transparent px-1.5 text-[13px] font-medium xs:px-2.5 xs:text-sm md:px-4"

const ContextTabs = ({ contexts, selectedId, onSelect }: Props) => {
  const activeIndex = contexts.findIndex((context) => context.id === selectedId)
  const measureRef = useRef<HTMLDivElement>(null)
  const [count, setCount] = useState(contexts.length)
  const selectedRef = useRef<HTMLButtonElement>(null)
  const focusContext = useLocation({
    select: ({ state }) => state.focusContext,
  })

  // Switching between short and explicit context URLs remounts the page.
  useLayoutEffect(() => {
    if (focusContext && document.activeElement === document.body) {
      selectedRef.current?.focus({ preventScroll: true })
    }
  }, [selectedId, focusContext])

  useLayoutEffect(() => {
    const row = measureRef.current

    if (!row) {
      return
    }

    // Measure intrinsic widths independently of the visible tabs stretching on mobile.
    const [menu, ...tabs] = Array.from(row.children)
    const measure = () => {
      setCount(
        visibleContextCount({
          widths: tabs.map((tab) => tab.getBoundingClientRect().width),
          activeIndex,
          available: row.getBoundingClientRect().width,
          gap: parseFloat(getComputedStyle(row).columnGap),
          menuWidth: menu.getBoundingClientRect().width,
        }),
      )
    }

    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(row)
    observer.observe(menu)
    tabs.forEach((tab) => {
      observer.observe(tab)
    })

    return () => observer.disconnect()
  }, [contexts, activeIndex])

  const { visible, hidden } = splitContextTabs(contexts, activeIndex, count)

  return (
    <div className="relative -mb-px flex min-w-0 flex-1 gap-1">
      <div
        ref={measureRef}
        aria-hidden="true"
        className="invisible absolute inset-0 flex gap-1 overflow-hidden *:shrink-0"
      >
        <span className={contextMenuTriggerClass}>
          <ContextMenuLabel count={contexts.length - 1} />
        </span>
        {contexts.map((context) => (
          <span key={context.id} className={tabClass}>
            <ContextLabel context={context} className="max-w-72" />
          </span>
        ))}
      </div>

      <ToggleGroup.Root
        type="single"
        aria-label="Ranking context"
        className="flex min-w-0 grow gap-1 md:grow-0"
        value={String(selectedId)}
        onValueChange={(value) => {
          if (value) {
            onSelect(Number(value))
          }
        }}
      >
        {visible.map((context) => (
          <ToggleGroup.Item
            key={context.id}
            ref={context.id === selectedId ? selectedRef : undefined}
            value={String(context.id)}
            className={cn(
              tabClass,
              "grow cursor-pointer text-muted-foreground outline-hidden hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset",
              context.id === selectedId &&
                "border-orange-700 bg-[#FF8C35]/9 hover:bg-[#FF8C35]/9 dark:border-[#FFA666]",
            )}
          >
            <ContextLabel
              context={context}
              className={cn(
                "max-w-72",
                context.id !== selectedId && "text-inherit dark:text-inherit",
              )}
            />
          </ToggleGroup.Item>
        ))}
      </ToggleGroup.Root>
      {hidden.length > 0 && (
        <ContextMenu
          contexts={contexts}
          hiddenContexts={hidden}
          selectedId={selectedId}
          onSelect={onSelect}
        />
      )}
    </div>
  )
}

export default ContextSelector
