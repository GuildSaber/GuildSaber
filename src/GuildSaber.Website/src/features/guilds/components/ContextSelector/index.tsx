import { ToggleGroup } from "radix-ui"
import {
  type ReactNode,
  useContext,
  useLayoutEffect,
  useRef,
  useState,
} from "react"
import { isDefined } from "remeda"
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

export const ContextBar = ({
  children,
  isPending,
}: {
  children: ReactNode
  isPending?: boolean
}) => {
  const hasSidePanel = useContext(SidebarPortalContext)?.hasContent

  return (
    <div
      className={cn(
        "relative flex items-center gap-1 border-b sm:gap-3",
        // Leave room for the floating Filters or Achievements button while scrolling.
        hasSidePanel && "max-lg:pr-10",
      )}
    >
      {children}
      {isPending && (
        <span
          role="status"
          aria-label="Switching ranking"
          className="absolute inset-x-0 bottom-0 h-0.5 bg-primary motion-safe:animate-pulse"
        />
      )}
    </div>
  )
}

const ContextSelector = ({ contexts, selectedId, onSelect }: Props) => {
  const available = contexts.filter((context) => isDefined(context.id))

  if (
    available.length < 2 ||
    !available.some((context) => context.id === selectedId)
  ) {
    return null
  }

  return (
    <ContextTabs
      contexts={available}
      selectedId={selectedId}
      onSelect={onSelect}
    />
  )
}

const tabClass =
  "inline-flex h-11 min-w-0 items-center justify-center rounded-t-lg border-b-2 border-transparent px-1.5 text-[13px] font-medium xs:px-2.5 xs:text-sm md:px-4"

const ContextTabs = ({ contexts, selectedId, onSelect }: Props) => {
  const measureRef = useRef<HTMLDivElement>(null)

  const [count, setCount] = useState(contexts.length)

  const activeIndex = contexts.findIndex((context) => context.id === selectedId)
  const { visible, hidden } = splitContextTabs(contexts, activeIndex, count)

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
